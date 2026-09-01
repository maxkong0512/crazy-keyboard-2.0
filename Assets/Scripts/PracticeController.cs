using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 打字练习流程控制器。
/// 
/// 它负责把 KeyboardInputHandler、ArticleRepository、JudgeEngine、ArticleDisplaySession、
/// ArticleQueueController 和 TypingModeController 连接起来，但不实现拼音算法本身。
/// </summary>
public sealed class PracticeController : MonoBehaviour
{
    [Header("输入与数据")]
    [SerializeField]
    [Tooltip("收集物理键盘字母并在 Space 时提交的输入组件。")]
    private KeyboardInputHandler keyboardInputHandler;

    [SerializeField]
    [Tooltip("按 articleId 加载 ArticleData 的文章仓库。未填写时尝试使用 ArticleRepository.Instance。")]
    private ArticleRepository articleRepository;

    [SerializeField]
    [Tooltip("当前文章完成后用于切换或重新开始的文章队列控制器。")]
    private ArticleQueueController articleQueueController;

    [SerializeField]
    [Tooltip("根据当前打字模式决定文章完成后切换下一篇还是重练当前篇。")]
    private TypingModeController typingModeController;

    [Header("显示")]
    [SerializeField]
    [Tooltip("显示验证通过的文章正文。")]
    private ArticleDisplaySession articleDisplaySession;

    [Header("验证设置")]
    [SerializeField]
    [Tooltip("JudgeEngine 的拼音容错等级。文章 contentDifficulty 不会自动转换为此设置。")]
    private JudgeDifficulty judgeDifficulty = JudgeDifficulty.Easy;

    [Header("正文显示模式")]
    [SerializeField]
    [Tooltip("验证后显示，或按标点逐句提前显示。")]
    private ArticleDisplayMode displayMode = ArticleDisplayMode.SentencePreview;

    [SerializeField]
    [Tooltip("每次 Space 提交时，最多向 JudgeEngine 提供多少个后续可打字目标。0 表示提供当前文章剩余全部目标。")]
    private int maxTargetsPerBatch;

    private KeyboardInputHandler _subscribedInput;
    private ArticleQueueController _subscribedQueue;
    private ArticleData _currentArticleData;
    private int _nextContentUnitIndex;
    private int _currentSentenceIndex;
    private int _lastVerifiedArticleIndex = -1;
    private bool _articleCompleted;

    /// <summary>当前加载的文章数据。</summary>
    public ArticleData CurrentArticleData { get { return _currentArticleData; } }

    /// <summary>当前文章内下一个待验证的 contentUnits 索引。</summary>
    public int NextContentUnitIndex { get { return _nextContentUnitIndex; } }

    /// <summary>当前文章是否已经完成。</summary>
    public bool IsCurrentArticleCompleted { get { return _articleCompleted; } }
    public ArticleDisplayMode CurrentDisplayMode { get { return displayMode; } }
    public int CurrentSentenceIndex { get { return _currentSentenceIndex; } }

    /// <summary>最近一次提交产生的验证结果。</summary>
    public JudgeBatchResult LastBatchResult { get; private set; }

    /// <summary>一次提交完成后触发，参数为原始验证结果。</summary>
    public event Action<JudgeBatchResult> BatchValidated;

    /// <summary>当前文章完成后触发，参数为模式控制器执行的动作。</summary>
    public event Action<TypingArticleCompletionAction> ArticleCompleted;

    private void OnEnable()
    {
        SubscribeToInput();
        SubscribeToQueue();
        TryLoadCurrentArticle();
    }

    private void Start()
    {
        SubscribeToInput();
        SubscribeToQueue();
        TryLoadCurrentArticle();
    }

    private void OnDisable()
    {
        UnsubscribeFromInput();
        UnsubscribeFromQueue();
    }

    /// <summary>允许外部在主菜单写入会话后主动加载当前文章。</summary>
    public bool ReloadCurrentPracticeArticle()
    {
        return TryLoadCurrentArticle();
    }

    /// <summary>切换正文显示模式，并从当前文章开头重新开始。</summary>
    public void SetDisplayModeAndRestart(ArticleDisplayMode mode)
    {
        displayMode = mode;
        if (articleDisplaySession != null)
        {
            articleDisplaySession.LoadCurrentArticleFromSession();
        }

        TryLoadCurrentArticle();
    }

    /// <summary>供测试或其他输入设备直接提交拼音。</summary>
    public JudgeBatchResult SubmitPinyin(string submittedPinyin)
    {
        if (_currentArticleData == null)
        {
            TryLoadCurrentArticle();
        }

        if (_currentArticleData == null)
        {
            Debug.LogWarning("PracticeController：没有可用的当前文章。", this);
            return null;
        }

        List<JudgeTargetCharacter> targets = BuildRemainingTargets();
        JudgeBatchResult result = JudgeEngine.ValidateBatch(submittedPinyin, targets, judgeDifficulty);
        LastBatchResult = result;

        int acceptedCount = CountContiguousAcceptedResults(result, targets);
        if (acceptedCount > 0)
        {
            JudgeBatchResult acceptedBatch = BuildAcceptedBatch(result, acceptedCount);
            int lastAcceptedArticleIndex = acceptedBatch.characterResults[acceptedCount - 1].articleIndex;
            _lastVerifiedArticleIndex = lastAcceptedArticleIndex;
            if (articleDisplaySession != null && displayMode == ArticleDisplayMode.VerifiedOnly)
            {
                articleDisplaySession.ApplyJudgeBatchResult(acceptedBatch);
            }

            AdvanceProgress(lastAcceptedArticleIndex);
            RefreshArticleDisplayForProgress();
        }

        if (keyboardInputHandler != null)
        {
            keyboardInputHandler.ClearInput();
        }

        if (BatchValidated != null)
        {
            BatchValidated(result);
        }

        if (!_articleCompleted && HasReachedEndOfArticle())
        {
            CompleteCurrentArticle();
        }

        return result;
    }

    /// <summary>清除当前文章练习进度并重新加载同一篇文章。</summary>
    public bool RestartCurrentArticle()
    {
        if (_currentArticleData == null)
        {
            return TryLoadCurrentArticle();
        }

        ResetProgress();
        if (articleDisplaySession != null)
        {
            articleDisplaySession.LoadCurrentArticleFromSession();
        }

        return true;
    }

    /// <summary>切换验证容错等级；不修改文章内容难度。</summary>
    public void SetJudgeDifficulty(JudgeDifficulty difficulty)
    {
        judgeDifficulty = difficulty;
    }

    private void HandleSubmitRequested(string submittedPinyin)
    {
        SubmitPinyin(submittedPinyin);
    }

    private void HandleCurrentArticleChanged(string articleId)
    {
        TryLoadCurrentArticle();
    }

    private bool TryLoadCurrentArticle()
    {
        GameSessionContext sessionContext = GameSessionContext.Instance;
        TypingSessionConfig session = sessionContext == null ? null : sessionContext.CurrentSession;
        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            return false;
        }

        int index = Mathf.Clamp(session.currentArticleIndex, 0, session.articleIds.Count - 1);
        string articleId = session.articleIds[index];
        ArticleRepository repository = articleRepository != null ? articleRepository : ArticleRepository.Instance;
        ArticleData articleData;
        if (repository == null || !repository.TryLoadArticle(articleId, out articleData))
        {
            _currentArticleData = null;
            return false;
        }

        _currentArticleData = articleData;
        ResetProgress();
        if (articleDisplaySession != null)
        {
            articleDisplaySession.LoadCurrentArticleFromSession();
        }
        RefreshArticleDisplayForProgress();
        return true;
    }

    private void ResetProgress()
    {
        _nextContentUnitIndex = 0;
        _currentSentenceIndex = 0;
        _lastVerifiedArticleIndex = -1;
        _articleCompleted = false;
        LastBatchResult = null;
        SkipNonTypeableUnits();
        SyncCurrentSentenceIndex();
    }

    private List<JudgeTargetCharacter> BuildRemainingTargets()
    {
        SkipNonTypeableUnits();
        List<JudgeTargetCharacter> targets = new List<JudgeTargetCharacter>();
        if (_currentArticleData == null || _currentArticleData.ContentUnits == null)
        {
            return targets;
        }

        int added = 0;
        for (int i = _nextContentUnitIndex; i < _currentArticleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = _currentArticleData.ContentUnits[i];
            if (unit == null || !unit.isTypeable || string.IsNullOrEmpty(unit.standardPinyin))
            {
                continue;
            }

            if (HasSentenceRanges() && unit.articleIndex > GetCurrentSentenceEndArticleIndex())
            {
                break;
            }

            targets.Add(new JudgeTargetCharacter(unit.text, unit.standardPinyin, unit.articleIndex));
            added++;
            if (maxTargetsPerBatch > 0 && added >= maxTargetsPerBatch)
            {
                break;
            }
        }

        return targets;
    }

    private int CountContiguousAcceptedResults(JudgeBatchResult result, List<JudgeTargetCharacter> targets)
    {
        if (result == null || result.characterResults == null || targets == null)
        {
            return 0;
        }

        int accepted = 0;
        for (int i = 0; i < result.characterResults.Count && i < targets.Count; i++)
        {
            JudgeCharacterResult characterResult = result.characterResults[i];
            JudgeTargetCharacter target = targets[i];
            if (characterResult == null || target == null ||
                characterResult.articleIndex != target.articleIndex ||
                (characterResult.verdict != JudgeVerdict.PASS && characterResult.verdict != JudgeVerdict.FUZZY_PASS))
            {
                break;
            }

            accepted++;
        }

        return accepted;
    }

    private static JudgeBatchResult BuildAcceptedBatch(JudgeBatchResult source, int acceptedCount)
    {
        JudgeBatchResult accepted = new JudgeBatchResult();
        accepted.batchId = source.batchId + "_accepted";
        accepted.triggeredAtUnixMilliseconds = source.triggeredAtUnixMilliseconds;
        for (int i = 0; i < acceptedCount; i++)
        {
            accepted.characterResults.Add(source.characterResults[i]);
            JudgeCharacterResult item = source.characterResults[i];
            if (item.verdict == JudgeVerdict.PASS) accepted.summary.passCount++;
            else accepted.summary.fuzzyPassCount++;
            accepted.summary.readableText += item.targetText ?? string.Empty;
        }

        return accepted;
    }

    private void AdvanceProgress(int lastAcceptedArticleIndex)
    {
        if (_currentArticleData == null || _currentArticleData.ContentUnits == null)
        {
            return;
        }

        for (int i = _nextContentUnitIndex; i < _currentArticleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = _currentArticleData.ContentUnits[i];
            if (unit != null && unit.articleIndex == lastAcceptedArticleIndex)
            {
                _nextContentUnitIndex = i + 1;
                break;
            }
        }

        SkipNonTypeableUnits();
        SyncCurrentSentenceIndex();
    }

    private bool HasReachedEndOfArticle()
    {
        SkipNonTypeableUnits();
        return _currentArticleData != null &&
               (_currentArticleData.ContentUnits == null || _nextContentUnitIndex >= _currentArticleData.ContentUnits.Count);
    }

    private void SkipNonTypeableUnits()
    {
        if (_currentArticleData == null || _currentArticleData.ContentUnits == null)
        {
            return;
        }

        while (_nextContentUnitIndex < _currentArticleData.ContentUnits.Count)
        {
            ArticleContentUnit unit = _currentArticleData.ContentUnits[_nextContentUnitIndex];
            if (unit != null && unit.isTypeable && !string.IsNullOrEmpty(unit.standardPinyin))
            {
                break;
            }

            _nextContentUnitIndex++;
        }
    }

    private bool HasSentenceRanges()
    {
        return _currentArticleData != null && _currentArticleData.Sentences != null && _currentArticleData.Sentences.Count > 0;
    }

    private int GetCurrentSentenceEndArticleIndex()
    {
        if (!HasSentenceRanges()) return int.MaxValue;
        int index = Mathf.Clamp(_currentSentenceIndex, 0, _currentArticleData.Sentences.Count - 1);
        return _currentArticleData.Sentences[index].endArticleIndex;
    }

    private void SyncCurrentSentenceIndex()
    {
        if (!HasSentenceRanges())
        {
            _currentSentenceIndex = 0;
            return;
        }

        for (int i = 0; i < _currentArticleData.Sentences.Count; i++)
        {
            ArticleSentenceRange range = _currentArticleData.Sentences[i];
            if (range != null && _nextContentUnitIndex < _currentArticleData.ContentUnits.Count)
            {
                ArticleContentUnit next = _currentArticleData.ContentUnits[_nextContentUnitIndex];
                if (next != null && next.articleIndex <= range.endArticleIndex)
                {
                    _currentSentenceIndex = i;
                    return;
                }
            }
        }

        _currentSentenceIndex = _currentArticleData.Sentences.Count - 1;
    }

    private void RefreshArticleDisplayForProgress()
    {
        if (articleDisplaySession == null || _currentArticleData == null) return;
        if (displayMode != ArticleDisplayMode.SentencePreview) return;

        if (!HasSentenceRanges())
        {
            articleDisplaySession.SetDisplayedArticleText(_currentArticleData.OriginalText, true);
            return;
        }

        int sentenceIndex = Mathf.Clamp(_currentSentenceIndex, 0, Math.Max(0, _currentArticleData.Sentences.Count - 1));
        string previewText = BuildTextThroughSentence(sentenceIndex);
        int verifiedCharacterCount = CountCharactersThroughArticleIndex(_lastVerifiedArticleIndex);
        articleDisplaySession.SetDisplayedArticleText(previewText, verifiedCharacterCount, true);
    }

    private int CountCharactersThroughArticleIndex(int articleIndex)
    {
        if (_currentArticleData == null || _currentArticleData.ContentUnits == null || articleIndex < 0) return 0;
        int count = 0;
        for (int i = 0; i < _currentArticleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = _currentArticleData.ContentUnits[i];
            if (unit == null || unit.articleIndex > articleIndex) break;
            count += string.IsNullOrEmpty(unit.text) ? 0 : unit.text.Length;
        }
        return count;
    }

    private string BuildTextThroughSentence(int sentenceIndex)
    {
        if (!HasSentenceRanges()) return string.Empty;
        int endArticleIndex = _currentArticleData.Sentences[Mathf.Clamp(sentenceIndex, 0, _currentArticleData.Sentences.Count - 1)].endArticleIndex;
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < _currentArticleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = _currentArticleData.ContentUnits[i];
            if (unit == null) continue;
            if (unit.articleIndex > endArticleIndex) break;
            builder.Append(unit.text ?? string.Empty);
        }
        return builder.ToString();
    }

    private void CompleteCurrentArticle()
    {
        _articleCompleted = true;
        TypingArticleCompletionAction action = TypingArticleCompletionAction.None;
        if (typingModeController != null)
        {
            action = typingModeController.HandleCurrentArticleCompleted();
        }

        if (ArticleCompleted != null)
        {
            ArticleCompleted(action);
        }

        // 队列控制器会先改变会话并触发显示刷新；这里重新读取目标数据，兼容单篇重启没有索引变化的情况。
        if (action != TypingArticleCompletionAction.None)
        {
            TryLoadCurrentArticle();
        }
    }

    private void SubscribeToInput()
    {
        if (keyboardInputHandler == _subscribedInput)
        {
            return;
        }

        UnsubscribeFromInput();
        _subscribedInput = keyboardInputHandler;
        if (_subscribedInput != null)
        {
            _subscribedInput.SubmitRequested += HandleSubmitRequested;
        }
    }

    private void UnsubscribeFromInput()
    {
        if (_subscribedInput != null)
        {
            _subscribedInput.SubmitRequested -= HandleSubmitRequested;
        }

        _subscribedInput = null;
    }

    private void SubscribeToQueue()
    {
        if (articleQueueController == _subscribedQueue)
        {
            return;
        }

        UnsubscribeFromQueue();
        _subscribedQueue = articleQueueController;
        if (_subscribedQueue != null)
        {
            _subscribedQueue.CurrentArticleChanged += HandleCurrentArticleChanged;
        }
    }

    private void UnsubscribeFromQueue()
    {
        if (_subscribedQueue != null)
        {
            _subscribedQueue.CurrentArticleChanged -= HandleCurrentArticleChanged;
        }

        _subscribedQueue = null;
    }
}
