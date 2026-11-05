using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class ForwardStrikeRuntimeCoordinator : MonoBehaviour
{
    [SerializeField, HideInInspector] private SentenceFocusArticleData articleData;
    [SerializeField] private SentenceFocusArticleLoader articleLoader;
    [SerializeField] private ForwardStrikeSentenceController sentenceController;
    [Tooltip("多个角色的统一控制器。配置后优先使用当前角色；为空时兼容旧版单 Fighter 引用。")]
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [Tooltip("旧版单 Fighter 引用。仅当 Fighter Group Controller 为空时使用。")]
    [SerializeField] private ForwardStrikeFighterController fighter;
    [SerializeField] private SentenceFocusHistoryController historyController;
    [Tooltip("逐句多配音音频控制器。为空时运行时自动查找场景中的音频控制器。")]
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private ForwardStrikeInputController inputController;
    [SerializeField] private ForwardStrikeArticleQueueController articleQueueController;
    [SerializeField] private ForwardStrikeValidationFeedbackAudio validationFeedbackAudio;
    [Tooltip("最后一个字验证通过且最后一句音频完成后，自动切换下一篇前的等待时间。")]
    [SerializeField, Min(0f)] private float autoAdvanceDelaySeconds = 1f;
    [SerializeField] private JudgeDifficulty difficulty = JudgeDifficulty.Normal;
    [SerializeField] private int startSentenceIndex;
    [SerializeField] private bool loadOnStart = true;

    private int activeSentenceIndex = -1;
    private Coroutine loadNextRoutine;
    private Coroutine autoAdvanceRoutine;
    private bool finalCharacterVerified;
    private bool finalSentenceAudioCompleted;
    private bool articleCompletionRecorded;
    private bool preservePracticeRepetitionOnReload;
    private int completedPracticeRepetitions;

    private ForwardStrikeFighterController ActiveFighter =>
        fighterGroupController != null ? fighterGroupController.CurrentFighter : fighter;

    private void Start()
    {
        if (articleLoader == null)
        {
            articleLoader = FindFirstObjectByType<SentenceFocusArticleLoader>();
        }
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
        if (articleQueueController == null)
        {
            articleQueueController = FindFirstObjectByType<ForwardStrikeArticleQueueController>();
        }
        if (validationFeedbackAudio == null)
        {
            validationFeedbackAudio = FindFirstObjectByType<ForwardStrikeValidationFeedbackAudio>();
        }
        if (inputController == null)
        {
            inputController = FindFirstObjectByType<ForwardStrikeInputController>();
        }
        if (audioController != null)
        {
            audioController.SentencePlaybackCompleted += HandleSentencePlaybackCompleted;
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

        // ArticleLoader 与 AudioController 的 Awake/Start 顺序可能不同。
        // 先等待文章 ID 匹配，再等待 catalog、voice 和 manifest 全部加载完成，
        // 避免 manifest 尚未完成时把标题音频误判为缺失并跳过。
        while (audioController != null && audioController.ArticleId != articleData.ArticleId)
        {
            yield return null;
        }

        while (audioController != null && audioController.IsAudioEnabled &&
               !audioController.IsReadyForPlayback)
        {
            yield return null;
        }

        if (audioController != null && audioController.IsAudioEnabled &&
            audioController.IsReadyForPlayback)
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
            ActiveFighter.PlayInputAttackSound();
        }
    }

    public JudgeDifficulty CurrentDifficulty => difficulty;

    public void SetValidationFeedbackSoundEnabled(bool enabled)
    {
        if (validationFeedbackAudio == null)
        {
            validationFeedbackAudio = FindFirstObjectByType<ForwardStrikeValidationFeedbackAudio>();
        }
        validationFeedbackAudio?.SetSoundEnabled(enabled);
    }

    public void SetDifficulty(JudgeDifficulty value)
    {
        difficulty = value;
    }

    public bool LoadArticle(SentenceFocusArticleData data)
    {
        if (data == null || sentenceController == null)
        {
            return false;
        }

        bool preserveRepetition = preservePracticeRepetitionOnReload;
        preservePracticeRepetitionOnReload = false;
        articleData = data;
        activeSentenceIndex = -1;
        CancelAutoAdvance();
        ResetArticleCompletionState();
        if (!preserveRepetition) completedPracticeRepetitions = 0;
        if (audioController != null)
        {
            // 必须先停止旧文章，避免旧音频与新文章开场音频衔接或重叠。
            // 若当前 ControlBoard 已暂停，AudioController 会保留暂停状态，
            // 新文章音频会等到按 Esc 调用 ResumeAudio() 后再播放。
            audioController.StopAudioAndClearQueue();
        }
        if (inputController == null)
        {
            inputController = FindFirstObjectByType<ForwardStrikeInputController>();
        }
        inputController?.ClearInput();

        if (fighterGroupController != null)
        {
            fighterGroupController.ResetCurrentFighterToSpawnPoint();
        }
        else if (ActiveFighter != null)
        {
            ActiveFighter.ResetToSpawnPointImmediate();
        }

        if (articleLoader == null)
        {
            articleLoader = FindFirstObjectByType<SentenceFocusArticleLoader>();
        }
        if (articleLoader != null)
        {
            articleLoader.LoadArticle(data);
        }

        LoadSentence(0);
        if (audioController != null)
        {
            StartCoroutine(EnqueueOpeningSentenceWhenReady());
        }
        return activeSentenceIndex == 0;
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
        validationFeedbackAudio?.PlayForResult(result);
        int acceptedCharacterCount = 0;
        if (historyController != null)
        {
            for (int i = 0; i < result.characterResults.Count; i++)
            {
                JudgeCharacterResult item = result.characterResults[i];
                if (item != null &&
                    (item.verdict == JudgeVerdict.PASS || item.verdict == JudgeVerdict.FUZZY_PASS))
                {
                    acceptedCharacterCount++;
                    historyController.RevealCharacter(item.articleIndex);
                }
            }
        }
        if (historyController == null)
        {
            for (int i = 0; i < result.characterResults.Count; i++)
            {
                JudgeCharacterResult item = result.characterResults[i];
                if (item != null && (item.verdict == JudgeVerdict.PASS || item.verdict == JudgeVerdict.FUZZY_PASS)) acceptedCharacterCount++;
            }
        }
        ForwardStrikeUserProfileStore profileStore = FindFirstObjectByType<ForwardStrikeUserProfileStore>();
        if (profileStore != null) profileStore.RecordTypedCharacters(articleData == null ? string.Empty : articleData.ArticleId, acceptedCharacterCount);
        if (acceptedCharacterCount > 0)
        {
            ForwardStrikeUserStatisticsService.Instance.UploadEvent(
                articleData == null ? string.Empty : articleData.ArticleId,
                acceptedCharacterCount,
                false);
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
                return;
            }

            // 当前句已是文章最后一句。验证完成和最后一句音频完成是两个并行条件，
            // 无论哪一个先完成，都要等另一个完成后再启动延迟切换。
            finalCharacterVerified = true;
            if (!articleCompletionRecorded)
            {
                articleCompletionRecorded = true;
                if (profileStore != null && articleData != null) profileStore.RecordArticleCompleted(articleData.ArticleId);
                ForwardStrikeUserStatisticsService.Instance.UploadEvent(
                    articleData == null ? string.Empty : articleData.ArticleId,
                    0,
                    true);
            }
            finalSentenceAudioCompleted = audioController == null ||
                !audioController.IsAudioEnabled ||
                audioController.IsSentencePlaybackCompleted(activeSentenceIndex + 1);
            TryStartAutoAdvance();
        }
    }

    public void LoadSentence(int index)
    {
        if (articleData == null || sentenceController == null || !articleData.TryGetSentence(index, out SentenceFocusSentenceRange sentence))
        {
            return;
        }

        activeSentenceIndex = index;
        finalCharacterVerified = false;
        finalSentenceAudioCompleted = false;
        sentenceController.LoadSentence(articleData, index);
        if (ActiveFighter != null)
        {
            ActiveFighter.StopAttackAndReturnToIdle();
        }
    }

    private void HandleSentencePlaybackCompleted(string completedArticleId, int audioSentenceIndex)
    {
        if (articleData == null || completedArticleId != articleData.ArticleId ||
            activeSentenceIndex < 0 || audioSentenceIndex != activeSentenceIndex + 1)
        {
            return;
        }

        if (!articleData.TryGetSentence(activeSentenceIndex + 1, out SentenceFocusSentenceRange nextSentence))
        {
            finalSentenceAudioCompleted = true;
            TryStartAutoAdvance();
        }
    }

    private void TryStartAutoAdvance()
    {
        if (!finalCharacterVerified || !finalSentenceAudioCompleted || autoAdvanceRoutine != null)
        {
            return;
        }

        autoAdvanceRoutine = StartCoroutine(AutoAdvanceAfterDelay());
    }

    private IEnumerator AutoAdvanceAfterDelay()
    {
        yield return new WaitForSecondsRealtime(autoAdvanceDelaySeconds);
        autoAdvanceRoutine = null;
        if (finalCharacterVerified && finalSentenceAudioCompleted)
        {
            AdvanceAfterPracticeRepetition();
        }
    }

    private void AdvanceAfterPracticeRepetition()
    {
        ForwardStrikeUserProfileStore profileStore = FindFirstObjectByType<ForwardStrikeUserProfileStore>();
        int target = articleQueueController != null
            ? articleQueueController.CurrentPracticeCount
            : (profileStore == null ? 8 : Mathf.Clamp(profileStore.CurrentProfile.practiceRepetitionsPerArticle, 1, 24));
        completedPracticeRepetitions++;
        if (completedPracticeRepetitions < target)
        {
            preservePracticeRepetitionOnReload = true;
            LoadArticle(articleData);
            return;
        }

        completedPracticeRepetitions = 0;
        if (articleQueueController != null)
        {
            articleQueueController.MoveToNextArticle(true);
        }
    }

    private void ResetArticleCompletionState()
    {
        finalCharacterVerified = false;
        finalSentenceAudioCompleted = false;
        articleCompletionRecorded = false;
    }

    private void CancelAutoAdvance()
    {
        if (autoAdvanceRoutine != null)
        {
            StopCoroutine(autoAdvanceRoutine);
            autoAdvanceRoutine = null;
        }
    }

    private void OnDestroy()
    {
        if (audioController != null)
        {
            audioController.SentencePlaybackCompleted -= HandleSentencePlaybackCompleted;
        }
        CancelAutoAdvance();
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
