using System.Collections;
using System;
using UnityEngine;

public sealed class ForwardStrikeFighterController : MonoBehaviour
{
    public enum ForwardStrikeState
    {
        Idle,
        ContinuousAttacking,
        MovingToDynamicTarget,
        ReturningToSpawnPoint
    }

    [SerializeField] private Animator animator;
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private Transform spawnPoint;
    [Tooltip("角色可见位置的锚点。运行时会让该锚点与 SpawnPoint 重合；为空时自动查找名称包含 VisualAnchor 的子物体。")]
    [SerializeField] private Transform visualAnchor;
    [SerializeField, Min(0f)] private float moveSpeed = 7f;
    [Tooltip("Fighter 返回 SpawnPoint 时使用的速度。")]
    [SerializeField, Min(0f)] private float returnSpeed = 7f;
    [Tooltip("目标为最后一个已验证文字的中心，并沿X轴向左偏移的距离。")]
    [SerializeField, Min(0f)] private float targetLeftOffset = 0f;
    [SerializeField] private string attackBool = "Attack";
    [SerializeField] private string runBool = "MoveForward";
    [Header("Animator 状态检测")]
    [SerializeField] private string animatorIdleStateName = "Idle";
    [Header("位置诊断")]
    [Tooltip("输出 SpawnPoint、Transform 和 Rigidbody2D 的世界/局部坐标。仅用于排查定位问题。")]
    [SerializeField] private bool logPositionDiagnostics = true;

    private Coroutine movementRoutine;
    private Vector3 dynamicTargetPosition;
    private int dynamicTargetSentence = -1;
    private int dynamicTargetArticle = -1;
    private bool dynamicTargetIsSentenceComplete;
    private bool hasDynamicTarget;
    private Vector3 deferredTargetPosition;
    private int deferredTargetSentence = -1;
    private int deferredTargetArticle = -1;
    private bool deferredTargetIsSentenceComplete;
    private bool hasDeferredTarget;
    private float lockedWorldY;
    private ForwardStrikeFighterAttackAudio attackAudio;
    private bool animatorIdleSnapshot;
    private bool animatorIdleSnapshotInitialized;

    public ForwardStrikeState State { get; private set; } = ForwardStrikeState.Idle;
    public bool IsMoving => State == ForwardStrikeState.MovingToDynamicTarget || State == ForwardStrikeState.ReturningToSpawnPoint;
    public bool IsReturning => State == ForwardStrikeState.ReturningToSpawnPoint;
    public bool HasPendingTarget => hasDynamicTarget;
    public int CurrentTargetArticleIndex => dynamicTargetArticle;
    public event Action ReturnedToSpawnPoint;
    public event Action BecameIdle;
    public event Action AnimatorBecameIdle;

    private void Awake()
    {
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
        if (body == null)
        {
            body = GetComponent<Rigidbody2D>();
        }
        attackAudio = GetComponentInChildren<ForwardStrikeFighterAttackAudio>(true);
        ResolveVisualAnchor();
        if (body != null)
        {
            // ForwardStrike 只允许水平移动，使用与旧 Fighter 控制器一致的
            // Rigidbody2D 初始化，避免重力、碰撞或物理求解改变 Y。
            body.bodyType = RigidbodyType2D.Dynamic;
            body.gravityScale = 0f;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.constraints |= RigidbodyConstraints2D.FreezePositionY;
            body.constraints |= RigidbodyConstraints2D.FreezeRotation;
            StopRigidbodyMotion();
        }
        LogPositionDiagnostics("AWAKE_BEFORE_SNAP");
        SnapToSpawnPointIfConfigured();
        LogPositionDiagnostics("AWAKE_AFTER_SNAP");
        animatorIdleSnapshot = IsAnimatorIdleOrEnteringIdle();
        animatorIdleSnapshotInitialized = true;
        StopAttackAndReturnToIdle();
    }

    private void OnEnable()
    {
        animatorIdleSnapshot = IsAnimatorIdleOrEnteringIdle();
        animatorIdleSnapshotInitialized = true;
    }

    private void Update()
    {
        bool animatorIsIdle = IsAnimatorIdleOrEnteringIdle();
        if (!animatorIdleSnapshotInitialized)
        {
            animatorIdleSnapshot = animatorIsIdle;
            animatorIdleSnapshotInitialized = true;
            return;
        }

        if (!animatorIdleSnapshot && animatorIsIdle)
        {
            AnimatorBecameIdle?.Invoke();
        }

        animatorIdleSnapshot = animatorIsIdle;
    }

    private bool IsAnimatorIdleOrEnteringIdle()
    {
        if (animator == null || string.IsNullOrWhiteSpace(animatorIdleStateName))
        {
            return false;
        }

        AnimatorStateInfo current = animator.GetCurrentAnimatorStateInfo(0);
        if (current.IsName(animatorIdleStateName))
        {
            return true;
        }

        return animator.IsInTransition(0) &&
            animator.GetNextAnimatorStateInfo(0).IsName(animatorIdleStateName);
    }

    public void LogPositionDiagnostics(string phase)
    {
        if (!logPositionDiagnostics)
        {
            return;
        }

        string spawn = spawnPoint == null
            ? "null"
            : $"name={spawnPoint.name} local={spawnPoint.localPosition} world={spawnPoint.position} parent={(spawnPoint.parent != null ? spawnPoint.parent.name : "<root>")}";
        string bodyPosition = body == null ? "null" : body.position.ToString();
        Debug.Log(
            $"[ForwardStrikePosition] phase={phase} fighter={name} " +
            $"fighterLocal={transform.localPosition} fighterWorld={transform.position} " +
            $"bodyWorld={bodyPosition} lockedY={lockedWorldY} spawn={spawn}",
            this);
    }

    /// <summary>
    /// 当前 Fighter 的独立 SpawnPoint 的世界 Y。未配置时回退到自身位置。
    /// </summary>
    public Transform ConfiguredSpawnPoint => spawnPoint;
    public float SpawnPointWorldY => spawnPoint != null ? spawnPoint.position.y : transform.position.y;

    /// <summary>
    /// 当前 Fighter 的世界 X，优先读取 Rigidbody2D，避免 Transform 尚未同步。
    /// </summary>
    public float WorldPositionX => body != null ? body.position.x : transform.position.x;

    /// <summary>
    /// 动态实例化 Fighter 后绑定它对应的 SpawnPoint，并立即刷新固定 Y。
    /// </summary>
    public void ConfigureSpawnPoint(Transform configuredSpawnPoint)
    {
        spawnPoint = configuredSpawnPoint;
        ResolveVisualAnchor();
        SnapToSpawnPointIfConfigured();
    }

    private void ResolveVisualAnchor()
    {
        if (visualAnchor != null)
        {
            return;
        }

        Transform[] children = GetComponentsInChildren<Transform>(true);
        foreach (Transform child in children)
        {
            if (child != transform && child.name.IndexOf("VisualAnchor", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                visualAnchor = child;
                return;
            }
        }
    }

    private Vector3 GetAnchorOffset()
    {
        return visualAnchor != null ? visualAnchor.position - transform.position : Vector3.zero;
    }

    private Vector3 GetRootPositionForSpawnPoint()
    {
        Vector3 spawnPosition = spawnPoint != null ? spawnPoint.position : transform.position;
        return spawnPosition - GetAnchorOffset();
    }

    private void SetSynchronizedWorldPosition(Vector3 target)
    {
        if (body != null)
        {
            body.position = new Vector2(target.x, target.y);
            body.linearVelocity = Vector2.zero;
            body.angularVelocity = 0f;
        }

        transform.position = target;
    }

    /// <summary>
    /// 切换角色时保留传入的世界 X，使用本 Fighter SpawnPoint 的 Y。
    /// </summary>
    public void PlaceAtHorizontalPosition(float worldX)
    {
        ResolveVisualAnchor();
        Vector3 current = transform.position;
        Vector3 anchorOffset = GetAnchorOffset();
        Vector3 target = new Vector3(worldX - anchorOffset.x, SpawnPointWorldY - anchorOffset.y, current.z);
        lockedWorldY = target.y;

        SetSynchronizedWorldPosition(target);
    }

    private void SnapToSpawnPointIfConfigured()
    {
        if (spawnPoint == null || spawnPoint == transform)
        {
            lockedWorldY = body != null ? body.position.y : transform.position.y;
            return;
        }

        ResolveVisualAnchor();
        Vector3 target = GetRootPositionForSpawnPoint();
        lockedWorldY = target.y;
        SetSynchronizedWorldPosition(new Vector3(target.x, target.y, transform.position.z));
    }

    /// <summary>
    /// 切换文章时清理当前动作、目标和物理状态，并立即回到本 Fighter 的 SpawnPoint。
    /// 与角色切换时保留 X 的 PlaceAtHorizontalPosition 不同，这里使用 SpawnPoint 的完整对齐位置。
    /// </summary>
    public void ResetToSpawnPointImmediate()
    {
        ResetToIdle();
        SnapToSpawnPointIfConfigured();
        StopRigidbodyMotion();
    }

    private void FixedUpdate()
    {
        if (body == null ||
            (State != ForwardStrikeState.MovingToDynamicTarget &&
             State != ForwardStrikeState.ReturningToSpawnPoint))
        {
            return;
        }

        Vector2 position = body.position;
        if (Mathf.Abs(position.y - lockedWorldY) > 0.0001f)
        {
            body.position = new Vector2(position.x, lockedWorldY);
        }

        if (Mathf.Abs(body.linearVelocity.y) > 0.0001f)
        {
            body.linearVelocity = new Vector2(body.linearVelocity.x, 0f);
        }
    }

    public void BeginContinuousAttack()
    {
        if (State == ForwardStrikeState.ReturningToSpawnPoint)
        {
            return;
        }
        SetAttack(true);
        if (!IsMoving)
        {
            SetState(ForwardStrikeState.ContinuousAttacking);
        }
    }

    public void PlayInputAttackSound()
    {
        if (attackAudio == null)
        {
            attackAudio = GetComponentInChildren<ForwardStrikeFighterAttackAudio>(true);
        }
        attackAudio?.PlayInputAttackSound();
    }

    public void StopAttackAndReturnToIdle()
    {
        SetAttack(false);
        StopRigidbodyMotion();
        if (State == ForwardStrikeState.ContinuousAttacking)
        {
            if (animator != null)
            {
                animator.Play("Idle", 0, 0f);
            }
            SetState(ForwardStrikeState.Idle);
        }
    }

    public void ReturnToSpawnPoint()
    {
        SetAttack(false);
        hasDynamicTarget = false;
        dynamicTargetIsSentenceComplete = false;
        StopMovementRoutine();
        if (spawnPoint != null && movementRoutine == null)
        {
            movementRoutine = StartCoroutine(ReturnToSpawnRoutine());
        }
    }

    /// <summary>
    /// 清除当前动作和所有移动目标，供 Fighter 角色切换时使用。
    /// 不修改文章、验证或音频状态，只重置本 Fighter 的运行状态。
    /// </summary>
    public void ResetToIdle()
    {
        StopMovementRoutine();
        hasDynamicTarget = false;
        hasDeferredTarget = false;
        dynamicTargetIsSentenceComplete = false;
        deferredTargetIsSentenceComplete = false;
        dynamicTargetSentence = -1;
        dynamicTargetArticle = -1;
        deferredTargetSentence = -1;
        deferredTargetArticle = -1;
        SetAttack(false);
        SetRun(false);
        SetState(ForwardStrikeState.Idle);
    }

    /// <summary>
    /// 设置唯一的最新目标。移动协程不会重启；移动中的目标会直接被更新。
    /// </summary>
    public void SetOrUpdateDynamicTarget(int sentenceIndex, int articleIndex, float worldX, bool sentenceComplete)
    {
        // 当前句已完成后，下一句目标不能打断“前往当前句最后目标→返回起点”的流程。
        // 先缓存下一句最新目标，返回起点后再转移为活动目标。
        if (dynamicTargetIsSentenceComplete || State == ForwardStrikeState.ReturningToSpawnPoint)
        {
            bool isNewerDeferred = sentenceIndex > deferredTargetSentence ||
                (sentenceIndex == deferredTargetSentence && articleIndex > deferredTargetArticle);
            if (!hasDeferredTarget || isNewerDeferred)
            {
                deferredTargetSentence = sentenceIndex;
                deferredTargetArticle = articleIndex;
                deferredTargetPosition = new Vector3(
                    worldX - targetLeftOffset,
                    transform.position.y,
                    transform.position.z
                );
                deferredTargetIsSentenceComplete = sentenceComplete;
                hasDeferredTarget = true;
            }
            return;
        }

        bool isNewer = sentenceIndex > dynamicTargetSentence ||
            (sentenceIndex == dynamicTargetSentence && articleIndex > dynamicTargetArticle);
        if (!isNewer && hasDynamicTarget)
        {
            return;
        }

        dynamicTargetSentence = sentenceIndex;
        dynamicTargetArticle = articleIndex;
        dynamicTargetPosition = new Vector3(
            worldX - targetLeftOffset,
            transform.position.y,
            transform.position.z
        );
        dynamicTargetIsSentenceComplete = sentenceComplete;
        hasDynamicTarget = true;

        // 返回 SpawnPoint 时不打断当前返回；新目标会暂存，抵达起点后再继续移动。
        if (State == ForwardStrikeState.ReturningToSpawnPoint)
        {
            return;
        }
        if (movementRoutine == null)
        {
            movementRoutine = StartCoroutine(MoveToDynamicTargetRoutine());
        }
    }

    private IEnumerator MoveToDynamicTargetRoutine()
    {
        lockedWorldY = transform.position.y;
        StopRigidbodyMotion();
        SetAttack(false);
        SetState(ForwardStrikeState.MovingToDynamicTarget);
        SetRun(true);

        while (hasDynamicTarget)
        {
            Vector3 target = dynamicTargetPosition;
            int targetSentence = dynamicTargetSentence;
            int targetArticle = dynamicTargetArticle;

            while (hasDynamicTarget && !dynamicTargetIsSentenceComplete)
            {
                float currentX = body != null ? body.position.x : transform.position.x;
                float nextX = Mathf.MoveTowards(currentX, dynamicTargetPosition.x, moveSpeed * Time.deltaTime);
                SetSynchronizedWorldPosition(new Vector3(nextX, lockedWorldY, transform.position.z));
                if (Mathf.Approximately(nextX, dynamicTargetPosition.x))
                {
                    SetSynchronizedWorldPosition(new Vector3(
                        dynamicTargetPosition.x,
                        lockedWorldY,
                        transform.position.z));
                    break;
                }
                yield return null;
            }

            bool targetWasUpdated = targetSentence != dynamicTargetSentence || targetArticle != dynamicTargetArticle;
            if (targetWasUpdated)
            {
                continue;
            }

            hasDynamicTarget = false;
            if (dynamicTargetIsSentenceComplete)
            {
                break;
            }
        }

        SetRun(false);
        SetAttack(false);
        if (hasDynamicTarget && dynamicTargetIsSentenceComplete)
        {
            yield break;
        }

        SetState(ForwardStrikeState.Idle);
        movementRoutine = null;

        if (!hasDynamicTarget && dynamicTargetIsSentenceComplete && spawnPoint != null)
        {
            movementRoutine = StartCoroutine(ReturnToSpawnRoutine());
        }
    }

    private IEnumerator ReturnToSpawnRoutine()
    {
        SetState(ForwardStrikeState.ReturningToSpawnPoint);

        // VisualAnchor 完成初始化/切换对齐后，lockedWorldY 就是本 Fighter 的固定根节点 Y。
        // 返回阶段只重新计算 X，不能再次使用 SpawnPoint 的原始 Y 覆盖已锁定的 Y。
        if (spawnPoint != null)
        {
            ResolveVisualAnchor();
            Vector3 anchorOffset = GetAnchorOffset();
            float targetX = spawnPoint.position.x - anchorOffset.x;
            Vector2 finalPosition = new Vector2(targetX, lockedWorldY);
            if (body != null)
            {
                body.position = finalPosition;
                body.linearVelocity = Vector2.zero;
                body.angularVelocity = 0f;
            }
            else
            {
                transform.position = new Vector3(finalPosition.x, finalPosition.y, transform.position.z);
            }
        }
        yield return null;

        SetRun(false);
        movementRoutine = null;
        SetState(ForwardStrikeState.Idle);
        ReturnedToSpawnPoint?.Invoke();

        // 将返回期间缓存的下一句目标转为活动目标，再开始向右移动。
        if (hasDeferredTarget)
        {
            dynamicTargetSentence = deferredTargetSentence;
            dynamicTargetArticle = deferredTargetArticle;
            dynamicTargetPosition = deferredTargetPosition;
            dynamicTargetIsSentenceComplete = deferredTargetIsSentenceComplete;
            hasDynamicTarget = true;
            hasDeferredTarget = false;
            movementRoutine = StartCoroutine(MoveToDynamicTargetRoutine());
        }
        else
        {
            // 没有缓存目标时，本次返回流程已经结束。
            // 必须清除上一句的完成标记，否则下一句会被错误地再次放入 deferredTarget，
            // 但此时已没有返回协程负责把它转移出来，表现为后续句子 Fighter 不动。
            dynamicTargetIsSentenceComplete = false;
        }
    }

    private void StopMovementRoutine()
    {
        if (movementRoutine != null)
        {
            StopCoroutine(movementRoutine);
            movementRoutine = null;
        }
        if (body != null)
        {
            body.linearVelocity = Vector2.zero;
        }
        SetRun(false);
        SetState(ForwardStrikeState.Idle);
    }

    private void SetState(ForwardStrikeState nextState)
    {
        ForwardStrikeState previousState = State;
        State = nextState;
        if (previousState != ForwardStrikeState.Idle && nextState == ForwardStrikeState.Idle)
        {
            BecameIdle?.Invoke();
        }
    }

    private void StopRigidbodyMotion()
    {
        if (body == null)
        {
            return;
        }

        body.linearVelocity = Vector2.zero;
        body.angularVelocity = 0f;
    }

    private void SetAttack(bool value)
    {
        if (animator == null || string.IsNullOrWhiteSpace(attackBool))
        {
            return;
        }

        // 当前 Fighter Animator 使用 SingleAttack/MultipleAttack Trigger；
        // 旧逻辑只按 Bool 处理会导致输入时完全跳过攻击动画。
        if (HasParameter(attackBool, AnimatorControllerParameterType.Trigger))
        {
            if (value)
            {
                animator.SetTrigger(attackBool);
            }
            else
            {
                animator.ResetTrigger(attackBool);
            }
            return;
        }

        // 保留对旧版 Bool 攻击参数的兼容。
        if (HasParameter(attackBool, AnimatorControllerParameterType.Bool))
        {
            animator.SetBool(attackBool, value);
        }
    }

    private void SetRun(bool value)
    {
        if (animator != null && HasParameter(runBool, AnimatorControllerParameterType.Bool))
        {
            animator.SetBool(runBool, value);
        }
    }

    private bool HasParameter(string parameterName, AnimatorControllerParameterType type)
    {
        if (animator == null || string.IsNullOrWhiteSpace(parameterName))
        {
            return false;
        }
        for (int i = 0; i < animator.parameters.Length; i++)
        {
            AnimatorControllerParameter parameter = animator.parameters[i];
            if (parameter.name == parameterName && parameter.type == type)
            {
                return true;
            }
        }
        return false;
    }
}
