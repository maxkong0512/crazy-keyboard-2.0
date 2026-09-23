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
    [SerializeField, Min(0f)] private float moveSpeed = 7f;
    [Tooltip("Fighter 返回 SpawnPoint 时使用的速度。")]
    [SerializeField, Min(0f)] private float returnSpeed = 7f;
    [SerializeField, Min(0f)] private float arrivalDistance = 0.02f;
    [Tooltip("目标为最后一个已验证文字的中心，并沿X轴向左偏移的距离。")]
    [SerializeField, Min(0f)] private float targetLeftOffset = 0f;
    [SerializeField] private string attackBool = "Attack";
    [SerializeField] private string runBool = "MoveForward";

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

    public ForwardStrikeState State { get; private set; } = ForwardStrikeState.Idle;
    public bool IsMoving => State == ForwardStrikeState.MovingToDynamicTarget || State == ForwardStrikeState.ReturningToSpawnPoint;
    public bool IsReturning => State == ForwardStrikeState.ReturningToSpawnPoint;
    public bool HasPendingTarget => hasDynamicTarget;
    public int CurrentTargetArticleIndex => dynamicTargetArticle;
    public event Action ReturnedToSpawnPoint;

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
        if (body != null)
        {
            // ForwardStrike 只允许水平移动，避免重力、碰撞或物理求解改变 Y。
            body.constraints |= RigidbodyConstraints2D.FreezePositionY;
            lockedWorldY = body.position.y;
        }
        StopAttackAndReturnToIdle();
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
            State = ForwardStrikeState.ContinuousAttacking;
        }
    }

    public void StopAttackAndReturnToIdle()
    {
        SetAttack(false);
        if (State == ForwardStrikeState.ContinuousAttacking)
        {
            State = ForwardStrikeState.Idle;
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
        SetAttack(false);
        State = ForwardStrikeState.MovingToDynamicTarget;
        SetRun(true);

        while (hasDynamicTarget)
        {
            Vector3 target = dynamicTargetPosition;
            int targetSentence = dynamicTargetSentence;
            int targetArticle = dynamicTargetArticle;

            while (hasDynamicTarget &&
                Mathf.Abs(transform.position.x - dynamicTargetPosition.x) > arrivalDistance)
            {
                float nextX = Mathf.MoveTowards(transform.position.x, dynamicTargetPosition.x, moveSpeed * Time.deltaTime);
                if (body != null)
                {
                    body.MovePosition(new Vector2(nextX, lockedWorldY));
                }
                else
                {
                    transform.position = new Vector3(nextX, lockedWorldY, transform.position.z);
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

        State = ForwardStrikeState.Idle;
        movementRoutine = null;

        if (!hasDynamicTarget && dynamicTargetIsSentenceComplete && spawnPoint != null)
        {
            movementRoutine = StartCoroutine(ReturnToSpawnRoutine());
        }
    }

    private IEnumerator ReturnToSpawnRoutine()
    {
        lockedWorldY = transform.position.y;
        State = ForwardStrikeState.ReturningToSpawnPoint;
        SetRun(true);
        while (!hasDynamicTarget && spawnPoint != null &&
            Mathf.Abs(transform.position.x - spawnPoint.position.x) > arrivalDistance)
        {
            float nextX = Mathf.MoveTowards(transform.position.x, spawnPoint.position.x, returnSpeed * Time.deltaTime);
            if (body != null)
            {
                body.MovePosition(new Vector2(nextX, lockedWorldY));
            }
            else
            {
                transform.position = new Vector3(nextX, lockedWorldY, transform.position.z);
            }
            yield return null;
        }

        if (!hasDynamicTarget && spawnPoint != null)
        {
            Vector3 finalPosition = new Vector3(spawnPoint.position.x, lockedWorldY, transform.position.z);
            if (body != null)
            {
                body.position = finalPosition;
            }
            else
            {
                transform.position = finalPosition;
            }
        }
        SetRun(false);
        movementRoutine = null;
        State = ForwardStrikeState.Idle;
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
        State = ForwardStrikeState.Idle;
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
