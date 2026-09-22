using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 管理按句聚焦模式的小人反应原型。
/// 当前只通过手工测试入口触发，后续再接入真实验证事件。
/// </summary>
[DisallowMultipleComponent]
public sealed class FighterReactionController : MonoBehaviour
{
    [Header("引用")]
    [SerializeField] private FighterCharacterController fighterCharacterController;
    [SerializeField] private TypingPositionPointer typingPositionPointer;
    [SerializeField] private RectTransform fighterRectTransform;

    [Header("手工测试目标")]
    [SerializeField] private SentenceCharacterView singleTarget;
    [SerializeField] private List<SentenceCharacterView> batchTargets = new List<SentenceCharacterView>();
    [SerializeField] private bool batchCompletesSentence;

    [Header("批次与失败动作")]
    [SerializeField, Min(0.05f)] private float singleAttackWait = 0.75f;
    [SerializeField, Min(0.01f)] private float failureDuration = 0.28f;
    [SerializeField, Min(0f)] private float failureShakeDistance = 16f;

    private Coroutine _reactionCoroutine;
    private Vector2 _idlePosition;

    /// <summary>一个字符完成攻击动画后触发。</summary>
    public event Action<SentenceCharacterView> CharacterHitCompleted;

    /// <summary>整个验证批次的攻击动画完成后触发。</summary>
    public event Action<SentenceVerificationBatch> BatchFinished;

    private void Awake()
    {
        if (fighterRectTransform == null && fighterCharacterController != null)
        {
            fighterRectTransform = fighterCharacterController.GetComponent<RectTransform>();
        }

        if (fighterRectTransform != null)
        {
            _idlePosition = fighterRectTransform.anchoredPosition;
        }
    }

    [ContextMenu("测试单字成功")]
    public void TestSingleSuccess()
    {
        if (singleTarget == null)
        {
            Debug.LogWarning("FighterReactionController：尚未设置 Single Target。", this);
            return;
        }

        var targets = new List<SentenceCharacterView> { singleTarget };
        PlayBatch(SentenceVerificationBatch.Success(targets));
    }

    [ContextMenu("测试多字符成功")]
    public void TestBatchSuccess()
    {
        if (batchTargets == null || batchTargets.Count == 0)
        {
            Debug.LogWarning("FighterReactionController：尚未设置 Batch Targets。", this);
            return;
        }

        PlayBatch(SentenceVerificationBatch.Success(batchTargets, batchCompletesSentence));
    }

    [ContextMenu("测试验证失败")]
    public void TestFailure()
    {
        if (_reactionCoroutine != null)
        {
            StopCoroutine(_reactionCoroutine);
        }

        _reactionCoroutine = StartCoroutine(FailureRoutine());
    }

    public void PlayBatch(SentenceVerificationBatch batch)
    {
        if (batch == null)
        {
            return;
        }

        if (_reactionCoroutine != null)
        {
            StopCoroutine(_reactionCoroutine);
        }

        _reactionCoroutine = StartCoroutine(BatchRoutine(batch));
    }

    public void PlayFailure()
    {
        TestFailure();
    }

    private IEnumerator BatchRoutine(SentenceVerificationBatch batch)
    {
        if (!batch.isSuccess || batch.acceptedCharacters == null || batch.acceptedCharacters.Count == 0)
        {
            yield return FailureRoutine();
            _reactionCoroutine = null;
            yield break;
        }

        if (typingPositionPointer != null)
        {
            typingPositionPointer.SetVisible(false);
        }

        foreach (SentenceCharacterView target in batch.acceptedCharacters)
        {
            if (target == null)
            {
                continue;
            }

            if (typingPositionPointer != null)
            {
                typingPositionPointer.BindToCharacter(target);
            }

            if (fighterCharacterController != null)
            {
                fighterCharacterController.PlayLightHit(target);
                yield return new WaitForSeconds(singleAttackWait);
            }

            if (CharacterHitCompleted != null)
            {
                CharacterHitCompleted(target);
            }
        }

        if (typingPositionPointer != null)
        {
            typingPositionPointer.SetVisible(true);
        }

        _reactionCoroutine = null;
        if (BatchFinished != null)
        {
            BatchFinished(batch);
        }
    }

    private IEnumerator FailureRoutine()
    {
        if (fighterRectTransform == null)
        {
            yield break;
        }

        Vector2 startPosition = fighterRectTransform.anchoredPosition;
        float elapsed = 0f;

        if (typingPositionPointer != null)
        {
            typingPositionPointer.SetVisible(true);
        }

        while (elapsed < failureDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / failureDuration);
            float shake = Mathf.Sin(normalized * Mathf.PI * 8f) * failureShakeDistance * (1f - normalized);
            fighterRectTransform.anchoredPosition = startPosition + new Vector2(shake, 0f);
            yield return null;
        }

        fighterRectTransform.anchoredPosition = _idlePosition;
        _reactionCoroutine = null;
    }
}
