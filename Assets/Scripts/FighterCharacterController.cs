using System.Collections;
using UnityEngine;

/// <summary>
/// 按句聚焦模式的原型小人控制器。
/// 当前使用立方体作为视觉对象，后续可以替换为正式角色而不改变外部接口。
/// </summary>
[DisallowMultipleComponent]
public sealed class FighterCharacterController : MonoBehaviour
{
    [Header("测试目标")]
    [SerializeField] private SentenceCharacterView initialTarget;

    [Header("引用")]
    [SerializeField] private RectTransform fighterRectTransform;
    [SerializeField] private RectTransform fighterSpawnPoint;
    [SerializeField] private RectTransform physicsGround;
    [SerializeField] private TypingPositionPointer typingPositionPointer;

    [Header("移动与攻击")]
    [SerializeField, Min(0.01f)] private float moveDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float attackDuration = 0.12f;
    [SerializeField, Min(0.01f)] private float returnDuration = 0.18f;
    [SerializeField] private float attackDistance = 42f;
    [SerializeField] private bool hidePointerDuringAttack = true;

    [Header("坐标诊断")]
    [SerializeField] private bool logCoordinateDiagnostics;

    private Coroutine _attackCoroutine;
    private Vector2 _idleAnchoredPosition;

    private void Awake()
    {
        if (fighterRectTransform == null)
        {
            fighterRectTransform = GetComponent<RectTransform>();
        }

        if (fighterRectTransform != null)
        {
            if (fighterSpawnPoint != null)
            {
                SetFighterCenterWorldPosition(fighterSpawnPoint.position);
            }

            _idleAnchoredPosition = fighterRectTransform.anchoredPosition;
        }
    }

    [ContextMenu("测试攻击初始目标")]
    public void TestAttackInitialTarget()
    {
        if (initialTarget == null)
        {
            Debug.LogWarning("FighterCharacterController：尚未设置 Initial Target。", this);
            return;
        }

        PlayLightHit(initialTarget);
    }

    public void PlayLightHit(SentenceCharacterView target)
    {
        if (target == null)
        {
            Debug.LogWarning("FighterCharacterController：目标字符为空。", this);
            return;
        }

        PlayLightHit(target.SlotRectTransform, target.HitEffect);
    }

    public void PlayLightHit(RectTransform target)
    {
        PlayLightHit(target, null);
    }

    private void PlayLightHit(RectTransform target, CharacterHitEffect hitEffect)
    {
        if (target == null || fighterRectTransform == null)
        {
            Debug.LogWarning("FighterCharacterController：目标字符或小人 RectTransform 为空。", this);
            return;
        }

        if (_attackCoroutine != null)
        {
            StopCoroutine(_attackCoroutine);
        }

        _attackCoroutine = StartCoroutine(AttackRoutine(target, hitEffect, true));
    }

    public IEnumerator PlayLightHitAndWait(RectTransform target)
    {
        yield return PlayLightHitAndWait(target, true);
    }

    public IEnumerator PlayLightHitAndWait(RectTransform target, bool returnToIdle)
    {
        if (target == null || fighterRectTransform == null)
        {
            Debug.LogWarning("FighterCharacterController：目标字符或小人 RectTransform 为空。", this);
            yield break;
        }

        yield return AttackRoutine(target, null, returnToIdle);
    }

    public IEnumerator MoveToTargetAndWait(RectTransform target)
    {
        if (target == null || fighterRectTransform == null)
        {
            Debug.LogWarning("FighterCharacterController：目标字符或小人 RectTransform 为空。", this);
            yield break;
        }

        RectTransform fighterParent = fighterRectTransform.parent as RectTransform;
        if (fighterParent == null)
        {
            yield break;
        }

        Vector2 targetPosition = CalculateStandPosition(target, fighterParent);
        yield return MoveTo(fighterRectTransform.anchoredPosition, targetPosition, moveDuration);
    }

    public void ReturnToIdle()
    {
        if (fighterRectTransform != null)
        {
            fighterRectTransform.anchoredPosition = _idleAnchoredPosition;
        }
    }

    public void AlignIdlePositionToPhysicsGround()
    {
        if (fighterRectTransform == null)
        {
            return;
        }

        float idleWorldX = fighterSpawnPoint != null
            ? fighterSpawnPoint.position.x
            : fighterRectTransform.position.x;

        SetFighterCenterWorldPosition(new Vector3(
            idleWorldX,
            CalculateGroundedCenterWorldY(),
            fighterRectTransform.position.z));

        _idleAnchoredPosition = fighterRectTransform.anchoredPosition;
    }

    private IEnumerator AttackRoutine(RectTransform target, CharacterHitEffect hitEffect, bool returnToIdle)
    {
        RectTransform fighterParent = fighterRectTransform.parent as RectTransform;
        if (fighterParent == null || target == null)
        {
            yield break;
        }

        Vector2 targetPosition = CalculateStandPosition(target, fighterParent);
        Vector2 attackStartPosition = fighterRectTransform.anchoredPosition;

        if (hidePointerDuringAttack && typingPositionPointer != null)
        {
            typingPositionPointer.SetVisible(false);
        }

        yield return MoveTo(attackStartPosition, targetPosition, moveDuration);

        Vector2 hitPosition = targetPosition + new Vector2(attackDistance * 0.65f, 0f);
        yield return MoveTo(targetPosition, hitPosition, attackDuration);

        if (hitEffect != null)
        {
            hitEffect.PlayHit();
        }

        yield return MoveTo(hitPosition, targetPosition, attackDuration);
        if (returnToIdle)
        {
            yield return MoveTo(targetPosition, _idleAnchoredPosition, returnDuration);
        }

        if (typingPositionPointer != null)
        {
            typingPositionPointer.SetVisible(true);
        }

        _attackCoroutine = null;
    }

    private Vector2 CalculateStandPosition(RectTransform target, RectTransform fighterParent)
    {
        Vector3 targetLeftWorld = target.TransformPoint(new Vector3(target.rect.xMin, target.rect.center.y, 0f));
        float fighterHalfWidthWorld = fighterRectTransform.rect.width * Mathf.Abs(fighterRectTransform.lossyScale.x) * 0.5f;
        Vector3 desiredWorld = new Vector3(
            targetLeftWorld.x - attackDistance - fighterHalfWidthWorld,
            CalculateGroundedCenterWorldY(),
            fighterRectTransform.position.z);

        Vector3 localFromParentOrigin = fighterParent.InverseTransformPoint(desiredWorld);
        Vector2 anchorReference = GetAnchorReferenceLocal(fighterParent, fighterRectTransform);
        Vector2 anchoredPosition = new Vector2(localFromParentOrigin.x, localFromParentOrigin.y) - anchorReference;

        if (logCoordinateDiagnostics)
        {
            string spawnPointPosition = fighterSpawnPoint != null
                ? fighterSpawnPoint.position.ToString()
                : "未设置";
            Debug.Log(
                $"Fighter 坐标诊断\\n" +
                $"Fighter 世界坐标: {fighterRectTransform.position}\\n" +
                $"FighterSpawnPoint 世界坐标: {spawnPointPosition}\\n" +
                $"目标字符左边界世界坐标: {targetLeftWorld}\\n" +
                $"计算出的 Fighter 停靠世界坐标: {desiredWorld}\\n" +
                $"FighterStage 原点局部坐标: {localFromParentOrigin}\\n" +
                $"Fighter anchor reference: {anchorReference}\\n" +
                $"最终 anchoredPosition: {anchoredPosition}",
                this);
        }

        return anchoredPosition;
    }

    private void SetFighterCenterWorldPosition(Vector3 worldPosition)
    {
        fighterRectTransform.position = new Vector3(
            worldPosition.x,
            worldPosition.y,
            fighterRectTransform.position.z);
    }

    private float CalculateGroundedCenterWorldY()
    {
        if (physicsGround == null)
        {
            Debug.LogWarning("FighterCharacterController：尚未设置 PhysicsGround，暂时使用当前 Fighter 的 Y。", this);
            return fighterRectTransform.position.y;
        }

        float groundTopWorldY;
        BoxCollider2D groundCollider = physicsGround.GetComponent<BoxCollider2D>();
        if (groundCollider != null)
        {
            groundTopWorldY = groundCollider.bounds.max.y;
        }
        else
        {
            Vector3[] corners = new Vector3[4];
            physicsGround.GetWorldCorners(corners);
            groundTopWorldY = Mathf.Max(corners[1].y, corners[2].y);
        }

        Vector3[] fighterCorners = new Vector3[4];
        fighterRectTransform.GetWorldCorners(fighterCorners);
        float fighterBottomWorldY = Mathf.Min(fighterCorners[0].y, fighterCorners[1].y);
        float centerToBottom = fighterRectTransform.position.y - fighterBottomWorldY;
        return groundTopWorldY + centerToBottom;
    }

    private static Vector2 GetAnchorReferenceLocal(RectTransform parent, RectTransform child)
    {
        Vector2 parentSize = parent.rect.size;
        Vector2 parentPivotOffset = Vector2.Scale(parentSize, parent.pivot);
        Vector2 anchorMin = Vector2.Scale(parentSize, child.anchorMin);
        Vector2 anchorMax = Vector2.Scale(parentSize, child.anchorMax);
        Vector2 anchorCenter = Vector2.Lerp(anchorMin, anchorMax, 0.5f);
        return anchorCenter - parentPivotOffset;
    }

    private IEnumerator MoveTo(Vector2 from, Vector2 to, float duration)
    {
        if (duration <= 0f)
        {
            fighterRectTransform.anchoredPosition = to;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            t = t * t * (3f - 2f * t);
            fighterRectTransform.anchoredPosition = Vector2.LerpUnclamped(from, to, t);
            yield return null;
        }

        fighterRectTransform.anchoredPosition = to;
    }
}
