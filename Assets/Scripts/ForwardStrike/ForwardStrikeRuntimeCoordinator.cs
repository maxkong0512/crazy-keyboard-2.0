using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class ForwardStrikeRuntimeCoordinator : MonoBehaviour
{
    [SerializeField, HideInInspector] private SentenceFocusArticleData articleData;
    [SerializeField] private ForwardStrikeSentenceController sentenceController;
    [SerializeField] private ForwardStrikeFighterController fighter;
    [SerializeField] private SentenceFocusHistoryController historyController;
    [SerializeField] private JudgeDifficulty difficulty = JudgeDifficulty.Normal;
    [SerializeField] private int startSentenceIndex;
    [SerializeField] private bool loadOnStart = true;

    private int activeSentenceIndex = -1;
    private Coroutine loadNextRoutine;

    private void Start()
    {
        SentenceFocusArticleLoader articleLoader = FindFirstObjectByType<SentenceFocusArticleLoader>();
        if (articleData == null && articleLoader != null)
        {
            articleData = articleLoader.ArticleData;
        }
        if (sentenceController == null)
        {
            sentenceController = FindFirstObjectByType<ForwardStrikeSentenceController>();
        }
        if (fighter == null)
        {
            fighter = FindFirstObjectByType<ForwardStrikeFighterController>();
        }
        if (historyController == null)
        {
            historyController = FindFirstObjectByType<SentenceFocusHistoryController>();
        }
        if (loadOnStart)
        {
            LoadSentence(startSentenceIndex);
        }
    }

    public void NotifyTypingStarted()
    {
        if (fighter != null)
        {
            fighter.BeginContinuousAttack();
        }
    }

    public void Submit(string submittedPinyin)
    {
        if (fighter != null)
        {
            fighter.StopAttackAndReturnToIdle();
        }
        if (string.IsNullOrWhiteSpace(submittedPinyin) || sentenceController == null)
        {
            return;
        }

        List<JudgeTargetCharacter> targets = sentenceController.BuildRemainingTargets();
        JudgeBatchResult result = JudgeEngine.ValidateBatch(submittedPinyin, targets, difficulty);
        if (result == null || result.characterResults == null || result.characterResults.Count == 0)
        {
            return;
        }

        bool accepted = sentenceController.ApplyResult(result, out int lastAcceptedArticleIndex);
        if (historyController != null)
        {
            for (int i = 0; i < result.characterResults.Count; i++)
            {
                JudgeCharacterResult item = result.characterResults[i];
                if (item != null &&
                    (item.verdict == JudgeVerdict.PASS || item.verdict == JudgeVerdict.FUZZY_PASS))
                {
                    historyController.RevealCharacter(item.articleIndex);
                }
            }
        }
        bool hasFailure = false;
        for (int i = 0; i < result.characterResults.Count; i++)
        {
            if (result.characterResults[i] != null && result.characterResults[i].verdict == JudgeVerdict.FAIL)
            {
                hasFailure = true;
                break;
            }
        }
        // 失败不会撤销已经通过的结果，也不会改变 Fighter 当前目标。
        // 只要本次提交中存在通过项，就继续使用最后一个通过字符作为最新目标。
        if (lastAcceptedArticleIndex < 0 || fighter == null ||
            !sentenceController.TryGetCharacterPosition(lastAcceptedArticleIndex, out Vector3 targetPosition))
        {
            return;
        }

        bool complete = sentenceController.IsSentenceComplete();
        fighter.SetOrUpdateDynamicTarget(activeSentenceIndex, lastAcceptedArticleIndex, targetPosition.x, complete);

        if (complete)
        {
            // 立即加载下一句，使 Judge 在 Fighter 返回 SpawnPoint 期间也能继续接收输入。
            // ForwardStrikeFighterController 会暂存下一句目标，返回完成后再移动过去。
            int nextIndex = activeSentenceIndex + 1;
            if (articleData != null && articleData.TryGetSentence(nextIndex, out SentenceFocusSentenceRange nextSentence))
            {
                LoadSentence(nextIndex);
            }
        }
    }

    public void LoadSentence(int index)
    {
        if (articleData == null || sentenceController == null || !articleData.TryGetSentence(index, out SentenceFocusSentenceRange sentence))
        {
            return;
        }

        activeSentenceIndex = index;
        sentenceController.LoadSentence(articleData, index);
        if (fighter != null)
        {
            fighter.StopAttackAndReturnToIdle();
        }
    }

    private IEnumerator LoadNextSentenceAfterFighterReturns()
    {
        // SetOrUpdateDynamicTarget 启动协程后，状态会在下一帧进入移动；先让移动流程建立。
        yield return null;
        while (fighter != null && (fighter.IsMoving || fighter.HasPendingTarget))
        {
            yield return null;
        }
        while (fighter != null && fighter.State != ForwardStrikeFighterController.ForwardStrikeState.Idle)
        {
            yield return null;
        }

        int nextIndex = activeSentenceIndex + 1;
        if (articleData != null && articleData.TryGetSentence(nextIndex, out SentenceFocusSentenceRange nextSentence))
        {
            LoadSentence(nextIndex);
        }
        loadNextRoutine = null;
    }
}
