using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 可替换的文字消失效果接口。
/// 自定义 MonoBehaviour 实现此接口后，可拖入 customDisappearEffect。
/// </summary>
public interface ITextDisappearEffect
{
    IEnumerator PlayDisappear(RectTransform character, float duration);
}

/// <summary>
/// 由 Fighter 攻击流程驱动当前句文字消失。
/// JudgeEngine 只负责验证；本组件负责攻击触发后的延迟、从左到右消失和默认淡出。
/// </summary>
[DisallowMultipleComponent]
public sealed class FighterAttackTextDisappearController : MonoBehaviour
{
    [Header("引用")]
    [SerializeField] private SentenceFocusCurrentSentenceController currentSentenceController;
    [Tooltip("Fighter 模型上的 Animator，用于确认攻击状态已经开始。")]
    [SerializeField] private Animator fighterAnimator;
    [Tooltip("可选的自定义消失效果组件；为空时使用默认淡出。")]
    [SerializeField] private MonoBehaviour customDisappearEffect;

    [Header("攻击到消失")]
    [Tooltip("从触发 Attack2/Attack 到开始文字消失的延迟。")]
    [SerializeField, Min(0f)] private float attackCompleteDelay = 0.5f;
    [Tooltip("等待攻击状态出现的最长时间。")]
    [SerializeField, Min(0.1f)] private float attackStateTimeout = 1f;
    [SerializeField] private string singleAttackStateName = "Attack2";
    [SerializeField] private string multipleAttackStateName = "Attack";

    [Header("文字消失")]
    [Tooltip("同一批次中文字从左到右逐个消失的间隔。")]
    [SerializeField, Min(0f)] private float disappearInterval;
    [Tooltip("没有设置自定义效果时使用的默认淡出时间。")]
    [SerializeField, Min(0f)] private float defaultFadeDuration = 0.2f;

    private ITextDisappearEffect ResolvedCustomEffect => customDisappearEffect as ITextDisappearEffect;

    public void Initialize(
        SentenceFocusCurrentSentenceController sentenceController,
        Fighter2DCharacterController fighterController)
    {
        if (currentSentenceController == null)
        {
            currentSentenceController = sentenceController;
        }

        if (fighterAnimator == null && fighterController != null)
        {
            fighterAnimator = fighterController.GetComponentInChildren<Animator>(true);
        }
    }

    public IEnumerator ProcessAcceptedBatch(IReadOnlyList<JudgeCharacterResult> acceptedResults, bool useMultipleAttack)
    {
        yield return ProcessAcceptedBatch(acceptedResults, useMultipleAttack, true);
    }

    public IEnumerator ProcessAcceptedBatch(
        IReadOnlyList<JudgeCharacterResult> acceptedResults,
        bool useMultipleAttack,
        bool waitForAttackStart)
    {
        if (acceptedResults == null || acceptedResults.Count == 0 || currentSentenceController == null)
        {
            yield break;
        }

        List<JudgeCharacterResult> orderedResults = new List<JudgeCharacterResult>();
        for (int i = 0; i < acceptedResults.Count; i++)
        {
            if (acceptedResults[i] != null)
            {
                orderedResults.Add(acceptedResults[i]);
            }
        }
        orderedResults.Sort((left, right) => left.articleIndex.CompareTo(right.articleIndex));

        if (waitForAttackStart)
        {
            yield return WaitForAttackStart(useMultipleAttack ? multipleAttackStateName : singleAttackStateName);
            if (attackCompleteDelay > 0f)
            {
                yield return new WaitForSeconds(attackCompleteDelay);
            }
        }

        for (int i = 0; i < orderedResults.Count; i++)
        {
            yield return DisappearOneAndFollowingPunctuation(orderedResults[i].articleIndex);
            if (disappearInterval > 0f && i < orderedResults.Count - 1)
            {
                yield return new WaitForSeconds(disappearInterval);
            }
        }
    }

    private IEnumerator WaitForAttackStart(string stateName)
    {
        if (fighterAnimator == null || string.IsNullOrWhiteSpace(stateName))
        {
            yield break;
        }

        int stateHash = Animator.StringToHash(stateName);
        float elapsed = 0f;
        while (elapsed < attackStateTimeout)
        {
            AnimatorStateInfo state = fighterAnimator.GetCurrentAnimatorStateInfo(0);
            if (state.shortNameHash == stateHash || state.IsTag("Attack"))
            {
                yield break;
            }
            elapsed += Time.deltaTime;
            yield return null;
        }
    }

    private IEnumerator DisappearOneAndFollowingPunctuation(int articleIndex)
    {
        yield return PlayCharacter(articleIndex);

        if (currentSentenceController.ArticleData == null ||
            !currentSentenceController.ArticleData.TryGetSentence(
                currentSentenceController.SentenceIndex,
                out SentenceFocusSentenceRange sentence) || sentence == null)
        {
            yield break;
        }

        IReadOnlyList<SentenceFocusContentUnit> units = currentSentenceController.ArticleData.ContentUnits;
        for (int i = 0; i < units.Count; i++)
        {
            SentenceFocusContentUnit unit = units[i];
            if (unit == null || unit.articleIndex != articleIndex)
            {
                continue;
            }

            for (int j = i + 1; j < units.Count; j++)
            {
                SentenceFocusContentUnit following = units[j];
                if (following == null || following.articleIndex > sentence.endArticleIndex)
                {
                    break;
                }
                if (following.articleIndex < sentence.startArticleIndex)
                {
                    continue;
                }
                if (following.isTypeable)
                {
                    break;
                }
                yield return PlayCharacter(following.articleIndex);
            }
            yield break;
        }
    }

    private IEnumerator PlayCharacter(int articleIndex)
    {
        if (!currentSentenceController.TryGetCharacter(articleIndex, out RectTransform character) || character == null)
        {
            yield break;
        }

        if (!character.gameObject.activeSelf)
        {
            yield break;
        }

        if (ResolvedCustomEffect != null)
        {
            yield return ResolvedCustomEffect.PlayDisappear(character, defaultFadeDuration);
            character.gameObject.SetActive(false);
        }
        else
        {
            yield return currentSentenceController.DisappearCharacter(articleIndex, defaultFadeDuration);
        }
    }
}
