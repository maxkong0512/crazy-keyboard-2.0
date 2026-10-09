using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class ForwardStrikeRuntimeCoordinator : MonoBehaviour
{
    [SerializeField, HideInInspector] private SentenceFocusArticleData articleData;
    [SerializeField] private ForwardStrikeSentenceController sentenceController;
    [Tooltip("多个角色的统一控制器。配置后优先使用当前角色；为空时兼容旧版单 Fighter 引用。")]
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [Tooltip("旧版单 Fighter 引用。仅当 Fighter Group Controller 为空时使用。")]
    [SerializeField] private ForwardStrikeFighterController fighter;
    [SerializeField] private SentenceFocusHistoryController historyController;
    [Tooltip("逐句多配音音频控制器。为空时运行时自动查找场景中的音频控制器。")]
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private JudgeDifficulty difficulty = JudgeDifficulty.Normal;
    [SerializeField] private int startSentenceIndex;
    [SerializeField] private bool loadOnStart = true;

    private int activeSentenceIndex = -1;
    private Coroutine loadNextRoutine;

    private ForwardStrikeFighterController ActiveFighter =>
        fighterGroupController != null ? fighterGroupController.CurrentFighter : fighter;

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
        if (fighterGroupController == null)
        {
            fighterGroupController = FindFirstObjectByType<ForwardStrikeFighterGroupController>();
        }
        if (fighter == null && fighterGroupController == null)
        {
            fighter = FindFirstObjectByType<ForwardStrikeFighterController>();
        }
        if (historyController == null)
        {
            historyController = FindFirstObjectByType<SentenceFocusHistoryController>();
        }
        if (audioController == null)
        {
            audioController = FindFirstObjectByType<SentenceFocusAudioController>();
        }
        if (loadOnStart)
        {
            LoadSentence(startSentenceIndex);
            StartCoroutine(EnqueueOpeningSentenceWhenReady());
        }
    }

    private IEnumerator EnqueueOpeningSentenceWhenReady()
    {
        if (audioController == null || articleData == null || activeSentenceIndex < 0)
        {
            yield break;
        }

        // ArticleLoader 与 AudioController 的 Awake/Start 顺序可能不同，
        // 等待音频控制器完成当前文章初始化后再播放开场句。
        while (audioController != null && audioController.ArticleId != articleData.ArticleId)
        {
            yield return null;
        }

        if (audioController != null)
        {
            audioController.EnqueueSentence(activeSentenceIndex);

            // 标题音频播放完成后无条件播放正文第一句，
            // 不等待第一句验证，也不改变后续正文按验证结果入队的逻辑。
            if (articleData.TryGetSentence(activeSentenceIndex, out SentenceFocusSentenceRange firstBodySentence))
            {
                audioController.EnqueueSentence(activeSentenceIndex + 1);
            }
        }
    }

    public void NotifyTypingStarted()
    {
        if (ActiveFighter != null)
        {
            ActiveFighter.BeginContinuousAttack();
        }
    }

    public void Submit(string submittedPinyin)
    {
        if (ActiveFighter != null)
        {
            ActiveFighter.StopAttackAndReturnToIdle();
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
        if (lastAcceptedArticleIndex < 0 || ActiveFighter == null ||
            !sentenceController.TryGetFighterTargetPosition(lastAcceptedArticleIndex, out Vector3 targetPosition))
        {
            return;
        }

        bool complete = sentenceController.IsSentenceComplete();
        ActiveFighter.SetOrUpdateDynamicTarget(activeSentenceIndex, lastAcceptedArticleIndex, targetPosition.x, complete);

        if (complete)
        {
            // 立即加载下一句，使 Judge 在 Fighter 返回 SpawnPoint 期间也能继续接收输入。
            // ForwardStrikeFighterController 会暂存下一句目标，返回完成后再移动过去。
            int nextIndex = activeSentenceIndex + 1;
            if (articleData != null && articleData.TryGetSentence(nextIndex, out SentenceFocusSentenceRange nextSentence))
            {
                // 当前句验证通过后才允许下一句进入音频队列；
                // AudioController 会等当前音频播放完后再顺序播放它。
                if (audioController != null)
                {
                    // 音频 0 是标题元数据，正文句子的音频索引整体 +1。
                    audioController.EnqueueSentence(nextIndex + 1);
                }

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
        if (ActiveFighter != null)
        {
            ActiveFighter.StopAttackAndReturnToIdle();
        }
    }

    private IEnumerator LoadNextSentenceAfterFighterReturns()
    {
        // SetOrUpdateDynamicTarget 启动协程后，状态会在下一帧进入移动；先让移动流程建立。
        yield return null;
        while (ActiveFighter != null && (ActiveFighter.IsMoving || ActiveFighter.HasPendingTarget))
        {
            yield return null;
        }
        while (ActiveFighter != null && ActiveFighter.State != ForwardStrikeFighterController.ForwardStrikeState.Idle)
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
