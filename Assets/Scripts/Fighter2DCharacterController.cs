using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Fighter2D 的基础动作控制器。
///
/// 当前版本只负责：
/// 1. 沿 X 轴移动
/// 2. 停靠到目标区域左侧
/// 3. 保持在 Ground 高度
/// 4. 单次攻击和多次攻击的流程入口
/// 5. 等待单次命中或连续命中完成
/// 6. 返回 SpawnPoint
///
/// 本组件不负责 Fighter 朝向、JudgeEngine 输入判断或文字消散效果。
/// </summary>
[DisallowMultipleComponent]
public sealed class Fighter2DCharacterController : MonoBehaviour
{
    public enum FighterActionState
    {
        Idle,
        MovingToTarget,
        StoppedAtTarget,
        SingleAttacking,
        [Obsolete("仅为旧版场景和测试接口保留；默认流程使用 Attacking。")]
        MultipleAttacking,
        WaitingForSingleHit,
        [Obsolete("仅为旧版场景和测试接口保留；默认流程使用 WaitingForAttackComplete。")]
        WaitingForConsecutiveHits,
        MovingToNextTarget,
        ReturningToSpawnPoint,
        Completed,
        Attacking,
        WaitingForAttackComplete
    }

    /// <summary>
    /// 一次 Fighter 动作批次的目标数据。
    /// targetArea 是当前批次的文字目标区域；
    /// nextTarget 是当前批次完成后，Fighter 要移动到的下一个目标。
    /// </summary>
    [Serializable]
    public sealed class Fighter2DHitBatch
    {
        public Transform targetArea;
        public List<Transform> completedTargets = new List<Transform>();
        public Transform nextTarget;
        public bool useMultipleAttack;
    }

    [Header("世界空间引用")]
    [Tooltip("Fighter 站立的平台 Collider2D，例如 Fighter2DStage/Ground 上的 BoxCollider2D。")]
    [SerializeField] private Collider2D groundCollider;

    [Tooltip("Fighter 返回的起点，例如 Fighter2DStage/FighterSpawnPoint。")]
    [SerializeField] private Transform spawnPoint;

    [Tooltip("Fighter 自身用于计算脚底高度的 Collider2D。如果为空，将自动查找子物体上的 Collider2D。")]
    [SerializeField] private Collider2D fighterCollider;

    [Tooltip("Fighter 根对象上的 Rigidbody2D。执行物理碰撞停靠时必须设置。")]
    [SerializeField] private Rigidbody2D fighterRigidbody;

    [Header("移动参数")]
    [SerializeField, Min(0.01f)] private float moveDuration = 0.25f;
    [SerializeField, Min(0f)] private float targetStopDistance = 0.05f;
    [SerializeField] private bool keepGroundHeight = true;

    [Header("攻击流程参数")]
    [Tooltip("进入攻击流程前是否强制先停靠到目标区域。")]
    [SerializeField] private bool moveToTargetBeforeAttack = true;

    [Tooltip("攻击动画尚未配置时，是否自动完成等待，仅用于基础移动测试。正式接入文字消散后建议关闭。")]
    [SerializeField] private bool autoCompleteHitWaitForTesting = true;

    [Tooltip("正式模式下等待攻击 Animator 状态完成的最长时间。")]
    [SerializeField, Min(0.5f)] private float attackAnimationTimeout = 5f;

    [Tooltip("攻击动画完成并恢复 Idle 后，开始前往下一个目标前的等待时间。整句完成返回 SpawnPoint 不使用此等待。")]
    [SerializeField, Min(0f)] private float attackToRunDelay = 0.5f;

    [Tooltip("收到 Attack 指令后，真正触发 Attack Animator 之前的等待时间。输入阶段和验证队列中的 Attack 都使用此参数。")]
    [SerializeField, Min(0f)] private float attackWindupDelay;

    [Header("Animator 参数")]
    [Tooltip("拖入 BURLY-MAN_1_swordsman_model 上的 Animator。")]
    [SerializeField] private Animator animator;

    [Tooltip("单次攻击 Trigger，对应 Animator 的 Idle → Attack2。")]
    [SerializeField] private string singleAttackTrigger = "SingleAttack";

    [Tooltip("多次攻击 Trigger，对应 Animator 的 Idle → Attack。")]
    [SerializeField] private string multipleAttackTrigger = "MultipleAttack";

    [Tooltip("向右移动时设置为 true，停止或非向右移动时设置为 false。")]
    [SerializeField] private string moveForwardParameter = "MoveForward";

    [Header("调试状态")]
    [SerializeField] private FighterActionState currentState = FighterActionState.Idle;
    [SerializeField] private bool logStateChanges;
    [Tooltip("输出 Fighter 移动、目标边界、停靠点和方向计算日志。仅用于诊断。") ]
    [SerializeField] private bool logPositionDiagnostics;

    private Coroutine activeRoutine;
    private bool singleHitCompleted;
    private bool consecutiveHitsCompleted;
    private Transform activeTargetArea;
    private float groundedY;
    private bool hasGroundedY;

    public FighterActionState CurrentState => currentState;
    public bool IsBusy => currentState != FighterActionState.Idle && currentState != FighterActionState.Completed;
    public float GroundedY => groundedY;

    public IEnumerator WaitAfterAttackBeforeMoving()
    {
        if (attackToRunDelay <= 0f)
        {
            yield break;
        }

        SetState(FighterActionState.Idle);
        SetMoveForwardAnimation(false);
        yield return new WaitForSeconds(attackToRunDelay);
    }

    private void Awake()
    {
        ResolveReferences();
        ConfigureRigidbody();
        AlignToSpawnPoint();
        CacheGroundedHeight();
        SetMoveForwardAnimation(false);
    }

    private void OnValidate()
    {
        if (moveDuration < 0.01f)
        {
            moveDuration = 0.01f;
        }

        if (targetStopDistance < 0f)
        {
            targetStopDistance = 0f;
        }
    }

    private void ResolveReferences()
    {
        if (fighterCollider == null)
        {
            fighterCollider = GetComponent<Collider2D>();

            if (fighterCollider == null)
            {
                fighterCollider = GetComponentInChildren<Collider2D>(true);
            }
        }

        if (fighterRigidbody == null)
        {
            fighterRigidbody = GetComponent<Rigidbody2D>();
        }

    }

    private void ConfigureRigidbody()
    {
        if (fighterRigidbody == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：未找到 Rigidbody2D，无法使用物理碰撞停靠。", this);
            return;
        }

        fighterRigidbody.bodyType = RigidbodyType2D.Dynamic;
        fighterRigidbody.gravityScale = 0f;
        fighterRigidbody.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        fighterRigidbody.interpolation = RigidbodyInterpolation2D.Interpolate;
        fighterRigidbody.constraints |= RigidbodyConstraints2D.FreezePositionY;
        fighterRigidbody.constraints |= RigidbodyConstraints2D.FreezeRotation;
        fighterRigidbody.linearVelocity = Vector2.zero;
        fighterRigidbody.angularVelocity = 0f;
    }

    /// <summary>
    /// 将 Fighter 对齐到 Ground 顶面。不会改变 X 和 Z。
    /// </summary>
    private void AlignToSpawnPoint()
    {
        if (spawnPoint == null)
        {
            return;
        }

        SetWorldPosition(spawnPoint.position.x, spawnPoint.position.y, spawnPoint.position.z);
    }

    public void AlignToGround()
    {
        ResolveReferences();
        CacheGroundedHeight();

        if (!keepGroundHeight || !hasGroundedY)
        {
            return;
        }

        SetWorldPosition(transform.position.x, groundedY, transform.position.z);
    }

    /// <summary>
    /// 开始执行一批命中流程。外部协调器应通过此入口驱动 Fighter。
    /// </summary>
    public void ExecuteHitBatch(Fighter2DHitBatch batch)
    {
        if (batch == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：Hit Batch 为空。", this);
            return;
        }

        if (IsBusy)
        {
            Debug.LogWarning(
                $"Fighter2DCharacterController：当前状态为 {currentState}，忽略新的 Hit Batch。",
                this);
            return;
        }

        StartRoutine(ExecuteHitBatchRoutine(batch));
    }

    /// <summary>
    /// 移动到指定目标区域的左侧并停靠。
    /// </summary>
    public void MoveToTargetArea(Transform targetArea)
    {
        if (targetArea == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：Target Area 为空。", this);
            return;
        }

        if (IsBusy)
        {
            Debug.LogWarning(
                $"Fighter2DCharacterController：当前状态为 {currentState}，无法开始新的移动。",
                this);
            return;
        }

        StartRoutine(MoveToTargetAreaRoutine(targetArea, FighterActionState.Idle));
    }

    /// <summary>
    /// 队列清空后，将 Fighter 直接闪现到目标文字左侧。
    /// 目标位置使用目标 Collider/Renderer/RectTransform 的世界边界计算，
    /// 不依赖移动速度、Run 动画或物理碰撞停止。
    /// </summary>
    public void TeleportToTargetArea(Transform targetArea)
    {
        if (targetArea == null)
        {
            return;
        }

        ResolveReferences();
        CacheGroundedHeight();
        float targetX = CalculateTargetStopX(targetArea);
        StopRigidbody();
        SetState(FighterActionState.MovingToNextTarget);
        SetWorldPosition(targetX, GroundedPositionY(), transform.position.z);
        StopRigidbody();
        SetMoveForwardAnimation(false);
        Physics2D.SyncTransforms();
        LogPositionDiagnostics("TELEPORT_TARGET target=" + targetArea.name + " targetX=" + targetX + " finalX=" + transform.position.x + " rbX=" + (fighterRigidbody != null ? fighterRigidbody.position.x : transform.position.x));
        SetState(FighterActionState.Idle);
    }

    /// <summary>
    /// 句子完成后直接闪现回 SpawnPoint，不播放 Run，也不执行移动协程。
    /// </summary>
    public void TeleportToSpawnPoint()
    {
        if (spawnPoint == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：Spawn Point 为空。", this);
            return;
        }

        ResolveReferences();
        StopRigidbody();
        SetState(FighterActionState.ReturningToSpawnPoint);
        SetWorldPosition(spawnPoint.position.x, spawnPoint.position.y, spawnPoint.position.z);
        StopRigidbody();
        SetMoveForwardAnimation(false);
        Physics2D.SyncTransforms();
        LogPositionDiagnostics("TELEPORT_SPAWN spawn=" + spawnPoint.name + " finalX=" + transform.position.x + " finalY=" + transform.position.y);
        SetState(FighterActionState.Idle);
    }

    /// <summary>
    /// 开始单次攻击，但不负责文字消散。RuntimeCoordinator 会在文字处理完成后调用 NotifySingleHitCompleted。
    /// </summary>
    public void BeginSingleAttack()
    {
        if (IsBusy)
        {
            Debug.LogWarning($"Fighter2DCharacterController：当前状态为 {currentState}，无法开始单次攻击。", this);
            return;
        }

        StartRoutine(ExecuteSingleAttackRoutine());
    }

    /// <summary>
    /// 开始统一的 Attack 动作，但不负责文字消散。
    /// </summary>
    public void BeginAttack()
    {
        if (IsBusy)
        {
            Debug.LogWarning($"Fighter2DCharacterController：当前状态为 {currentState}，无法开始 Attack。", this);
            return;
        }

        StartRoutine(ExecuteAttackRoutine());
    }

    /// <summary>
    /// 用户按 Space 提交当前拼音时停止输入阶段的持续攻击。
    /// 传送带模式下 Fighter 不移动，只负责固定位置的攻击反馈。
    /// </summary>
    public void StopAttackAndReturnToIdle()
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        StopRigidbody();
        SetMoveForwardAnimation(false);
        if (animator != null)
        {
            if (!string.IsNullOrWhiteSpace(singleAttackTrigger))
            {
                animator.ResetTrigger(singleAttackTrigger);
            }
            if (!string.IsNullOrWhiteSpace(multipleAttackTrigger))
            {
                animator.ResetTrigger(multipleAttackTrigger);
            }
            animator.Play("Idle", 0, 0f);
        }

        SetState(FighterActionState.Idle);
    }

    /// <summary>
    /// 旧版兼容入口。默认流程不再使用 MultipleAttack 语义。
    /// </summary>
    [Obsolete("请使用 BeginAttack。")]
    public void BeginMultipleAttack()
    {
        BeginAttack();
    }

    /// <summary>
    /// 通知控制器：单个字符已经完成消散或命中后处理。
    /// 由当前句文字控制器调用，不由 Fighter 自己执行文字消散。
    /// </summary>
    public void NotifySingleHitCompleted()
    {
        singleHitCompleted = true;
    }

    /// <summary>
    /// 通知控制器：本批次连续字符已经全部按顺序完成消散或命中后处理。
    /// </summary>
    public void NotifyConsecutiveHitsCompleted()
    {
        consecutiveHitsCompleted = true;
    }

    /// <summary>
    /// 返回 FighterSpawnPoint。
    /// </summary>
    public void ReturnToSpawnPoint()
    {
        if (spawnPoint == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：Spawn Point 为空。", this);
            return;
        }

        if (IsBusy)
        {
            Debug.LogWarning(
                $"Fighter2DCharacterController：当前状态为 {currentState}，无法返回 Spawn Point。",
                this);
            return;
        }

        StartRoutine(ReturnToSpawnPointRoutine());
    }

    [ContextMenu("Align Fighter To Ground")]
    private void AlignToGroundFromContextMenu()
    {
        AlignToGround();
    }

    private IEnumerator ExecuteHitBatchRoutine(Fighter2DHitBatch batch)
    {
        if (batch.targetArea == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：Hit Batch 的 Target Area 为空。", this);
            yield break;
        }

        if (moveToTargetBeforeAttack)
        {
            yield return MoveToTargetAreaRoutine(batch.targetArea, FighterActionState.StoppedAtTarget);
        }
        else
        {
            SetState(FighterActionState.StoppedAtTarget);
        }

        if (batch.useMultipleAttack)
        {
            yield return ExecuteAttackRoutine();
        }
        else
        {
            yield return ExecuteSingleAttackRoutine();
        }

        if (batch.nextTarget != null)
        {
            SetState(FighterActionState.MovingToNextTarget);
            yield return MoveToTargetAreaRoutine(batch.nextTarget, FighterActionState.Idle);
        }
        else
        {
            SetState(FighterActionState.Completed);
        }
    }

    private IEnumerator ExecuteSingleAttackRoutine()
    {
        SetState(FighterActionState.SingleAttacking);
        PlaySingleAttackAnimation();

        SetState(FighterActionState.WaitingForSingleHit);
        singleHitCompleted = autoCompleteHitWaitForTesting;

        if (!singleHitCompleted)
        {
            yield return WaitForAttackAnimation("Attack2");
        }
    }

    private IEnumerator ExecuteAttackRoutine()
    {
        SetState(FighterActionState.Attacking);

        if (attackWindupDelay > 0f)
        {
            yield return new WaitForSeconds(attackWindupDelay);
        }

        PlayMultipleAttackAnimation();

        SetState(FighterActionState.WaitingForAttackComplete);
        consecutiveHitsCompleted = autoCompleteHitWaitForTesting;

        if (!consecutiveHitsCompleted)
        {
            yield return WaitForAttackAnimation("Attack");
        }
    }

    private IEnumerator WaitForAttackAnimation(string stateName)
    {
        if (animator == null)
        {
            Debug.LogWarning("Fighter2DCharacterController：Animator 为空，无法等待攻击动画；将结束攻击等待。", this);
            CompleteCurrentAttackWait();
            yield break;
        }

        float elapsed = 0f;
        bool enteredAttackState = false;
        while (elapsed < attackAnimationTimeout)
        {
            AnimatorStateInfo state = animator.GetCurrentAnimatorStateInfo(0);
            bool isAttackState = state.shortNameHash == Animator.StringToHash(stateName) || state.IsTag("Attack");

            if (isAttackState)
            {
                enteredAttackState = true;
            }
            else if (enteredAttackState &&
                     state.IsName("Idle") &&
                     !animator.IsInTransition(0))
            {
                // 攻击状态已经播放完，并且 Animator 已完全回到 Idle；
                // 此时才允许协调器开始移动或返回 SpawnPoint。
                CompleteCurrentAttackWait();
                yield break;
            }

            elapsed += Time.deltaTime;
            yield return null;
        }

        Debug.LogWarning(
            $"Fighter2DCharacterController：等待攻击动画 {stateName} 超时（{attackAnimationTimeout:F1}s），继续流程。",
            this);
        CompleteCurrentAttackWait();
    }

    private void CompleteCurrentAttackWait()
    {
        if (currentState == FighterActionState.WaitingForSingleHit)
        {
            singleHitCompleted = true;
        }

        if (currentState == FighterActionState.WaitingForAttackComplete)
        {
            consecutiveHitsCompleted = true;
        }
    }

    private IEnumerator MoveToTargetAreaRoutine(Transform targetArea, FighterActionState stateAfterMove)
    {
        if (targetArea == null)
        {
            yield break;
        }

        ResolveReferences();
        CacheGroundedHeight();
        SetState(FighterActionState.MovingToTarget);

        float targetX = CalculateTargetStopX(targetArea);
        float startX = transform.position.x;
        float distance = targetX - startX;
        activeTargetArea = targetArea;
        LogTargetMoveCalculation(targetArea, targetX, startX, distance);

        if (fighterRigidbody == null || Mathf.Abs(distance) <= 0.001f)
        {
            StopRigidbody();
            SetWorldPosition(targetX, GroundedPositionY(), transform.position.z);
            SetMoveForwardAnimation(false);
            activeTargetArea = null;
            SetState(stateAfterMove);
            yield break;
        }

        float duration = Mathf.Max(0.01f, moveDuration);
        float speed = Mathf.Abs(distance) / duration;
        float direction = Mathf.Sign(distance);
        LogPositionDiagnostics("MOVE_START target=" + targetArea.name + " targetX=" + targetX + " startX=" + startX + " distance=" + distance + " direction=" + direction + " speed=" + speed + " velocityX=" + (direction * speed));
        SetMoveForwardAnimation(direction > 0f);

        while (true)
        {
            float currentX = transform.position.x;
            bool reachedTarget = direction > 0f
                ? currentX >= targetX - 0.001f
                : currentX <= targetX + 0.001f;

            if (reachedTarget)
            {
                break;
            }

            fighterRigidbody.linearVelocity = new Vector2(direction * speed, 0f);
            yield return new WaitForFixedUpdate();
        }

        StopRigidbody();
        SetWorldPosition(targetX, GroundedPositionY(), transform.position.z);
        SetMoveForwardAnimation(false);
        LogPositionDiagnostics("MOVE_END target=" + targetArea.name + " finalX=" + transform.position.x + " targetX=" + targetX + " stopReason=targetX stateAfter=" + stateAfterMove);
        activeTargetArea = null;
        SetState(stateAfterMove);
    }

    private IEnumerator ReturnToSpawnPointRoutine()
    {
        SetState(FighterActionState.ReturningToSpawnPoint);
        SetMoveForwardAnimation(false);

        ResolveReferences();
        CacheGroundedHeight();
        StopRigidbody();

        float targetX = spawnPoint.position.x;
        float startX = transform.position.x;
        float distance = targetX - startX;
        LogPositionDiagnostics("RETURN_START spawn=" + spawnPoint.name + " spawnX=" + targetX + " startX=" + startX + " distance=" + distance);

        if (fighterRigidbody != null && Mathf.Abs(distance) > 0.001f)
        {
            float duration = Mathf.Max(0.01f, moveDuration);
            float speed = Mathf.Abs(distance) / duration;
            float direction = Mathf.Sign(distance);
            LogPositionDiagnostics("RETURN_MOVE spawnX=" + targetX + " startX=" + startX + " direction=" + direction + " speed=" + speed + " velocityX=" + (direction * speed));
            fighterRigidbody.linearVelocity = new Vector2(direction * speed, 0f);

            while ((direction > 0f && transform.position.x < targetX) ||
                   (direction < 0f && transform.position.x > targetX))
            {
                yield return new WaitForFixedUpdate();
            }
        }

        StopRigidbody();
        SetWorldPosition(targetX, spawnPoint.position.y, spawnPoint.position.z);
        LogPositionDiagnostics("RETURN_END finalX=" + transform.position.x + " spawnX=" + targetX);
        SetState(FighterActionState.Idle);
    }

    private void LogTargetMoveCalculation(Transform targetArea, float targetX, float startX, float distance)
    {
        if (targetArea == null)
        {
            return;
        }

        Bounds targetBounds = GetWorldBounds(targetArea);
        Bounds fighterBounds = fighterCollider != null ? fighterCollider.bounds : new Bounds(transform.position, Vector3.zero);
        LogPositionDiagnostics("TARGET target=" + targetArea.name + " active=" + targetArea.gameObject.activeInHierarchy + " targetPosX=" + targetArea.position.x + " boundsMinX=" + targetBounds.min.x + " boundsMaxX=" + targetBounds.max.x + " fighterPosX=" + transform.position.x + " rbX=" + (fighterRigidbody != null ? fighterRigidbody.position.x : transform.position.x) + " fighterMinX=" + fighterBounds.min.x + " fighterMaxX=" + fighterBounds.max.x + " halfWidth=" + GetFighterHalfWidth() + " stopDistance=" + targetStopDistance + " targetX=" + targetX + " distance=" + distance);
    }

    private void LogPositionDiagnostics(string message)
    {
        SentenceFocusDataFlowLogger.LogFighter(
            "POSITION state=" + currentState + " x=" + transform.position.x + " y=" + transform.position.y + " " + message);

        if (logPositionDiagnostics)
        {
            Debug.Log("[FIGHTER_POSITION] " + message, this);
        }
    }

    private float CalculateTargetStopX(Transform targetArea)
    {
        Bounds targetBounds = GetWorldBounds(targetArea);
        float fighterHalfWidth = GetFighterHalfWidth();
        return targetBounds.min.x - targetStopDistance - fighterHalfWidth;
    }

    private Bounds GetWorldBounds(Transform targetArea)
    {
        Collider2D targetCollider = targetArea.GetComponentInChildren<Collider2D>(true);
        if (targetCollider != null)
        {
            return targetCollider.bounds;
        }

        Renderer targetRenderer = targetArea.GetComponentInChildren<Renderer>(true);
        if (targetRenderer != null)
        {
            return targetRenderer.bounds;
        }

        RectTransform targetRect = targetArea as RectTransform;
        if (targetRect != null)
        {
            Vector3[] corners = new Vector3[4];
            targetRect.GetWorldCorners(corners);
            Bounds rectBounds = new Bounds(corners[0], Vector3.zero);
            for (int i = 1; i < corners.Length; i++)
            {
                rectBounds.Encapsulate(corners[i]);
            }
            return rectBounds;
        }

        return new Bounds(targetArea.position, Vector3.zero);
    }

    private float GetFighterHalfWidth()
    {
        if (fighterCollider != null)
        {
            return fighterCollider.bounds.extents.x;
        }

        Renderer fighterRenderer = GetComponentInChildren<Renderer>(true);
        return fighterRenderer != null ? fighterRenderer.bounds.extents.x : 0f;
    }

    private void CacheGroundedHeight()
    {
        if (!keepGroundHeight || groundCollider == null || fighterCollider == null)
        {
            hasGroundedY = false;
            return;
        }

        float groundTopY = groundCollider.bounds.max.y;
        float fighterBottomY = fighterCollider.bounds.min.y;
        float centerToBottom = transform.position.y - fighterBottomY;
        groundedY = groundTopY + centerToBottom;
        hasGroundedY = true;
    }

    private float GroundedPositionY()
    {
        return keepGroundHeight && hasGroundedY ? groundedY : transform.position.y;
    }

    private void StopRigidbody()
    {
        if (fighterRigidbody == null)
        {
            return;
        }

        fighterRigidbody.linearVelocity = Vector2.zero;
        fighterRigidbody.angularVelocity = 0f;
    }

    private void SetWorldPosition(float x, float y, float z)
    {
        if (fighterRigidbody != null)
        {
            fighterRigidbody.position = new Vector2(x, y);
        }
        else
        {
            transform.position = new Vector3(x, y, z);
        }
    }

    private void StartRoutine(IEnumerator routine)
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
        }

        activeRoutine = StartCoroutine(RunAndClearRoutine(routine));
    }

    private IEnumerator RunAndClearRoutine(IEnumerator routine)
    {
        yield return routine;
        activeRoutine = null;

        if (currentState != FighterActionState.Idle &&
            currentState != FighterActionState.Completed)
        {
            SetState(FighterActionState.Idle);
        }
    }

    private void SetState(FighterActionState nextState)
    {
        FighterActionState previousState = currentState;
        currentState = nextState;

        SentenceFocusDataFlowLogger.LogFighter(
            "STATE " + previousState + " -> " + nextState +
            " position=(" + transform.position.x + "," + transform.position.y + ")" +
            " activeTarget=" + (activeTargetArea != null ? activeTargetArea.name : "<none>"));

        if (logStateChanges)
        {
            Debug.Log($"Fighter2D 状态：{nextState}", this);
        }
    }

    private void PlaySingleAttackAnimation()
    {
        if (animator != null && !string.IsNullOrWhiteSpace(singleAttackTrigger))
        {
            animator.SetTrigger(singleAttackTrigger);
        }
    }

    private void PlayMultipleAttackAnimation()
    {
        if (animator != null && !string.IsNullOrWhiteSpace(multipleAttackTrigger))
        {
            animator.SetTrigger(multipleAttackTrigger);
        }
    }

    private void SetMoveForwardAnimation(bool isMovingForward)
    {
        if (animator != null && !string.IsNullOrWhiteSpace(moveForwardParameter))
        {
            animator.SetBool(moveForwardParameter, isMovingForward);
        }
    }
}
