using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>Crazy Keyboard 2.0 当前支持的两种打字模式。</summary>
public enum TypingModeKind
{
    /// <summary>按当前文章队列顺序练习，最后一篇完成后回到第一篇。</summary>
    QueueLoop = 0,

    /// <summary>只重复练习当前选中的一篇文章。</summary>
    SingleArticleLoop = 1
}

/// <summary>当前打字模式改变时传给 Inspector 的模式 ID。</summary>
[Serializable]
public sealed class TypingModeChangedEvent : UnityEvent<string>
{
}

/// <summary>文章完成后，模式控制器执行的动作。</summary>
public enum TypingArticleCompletionAction
{
    None = 0,
    MoveToNextArticle = 1,
    RestartCurrentArticle = 2
}

/// <summary>
/// 管理 Crazy Keyboard 2.0 的两种打字模式。
/// 
/// QueueLoop：按 GameSessionContext.articleIds 顺序练习，最后一篇完成后回到第一篇。
/// SingleArticleLoop：始终重新练习当前文章，不切换到队列中的其他文章。
/// 本组件不实现 JudgeEngine 的判定规则，只负责模式状态和文章完成后的流程选择。
/// </summary>
public sealed class TypingModeController : MonoBehaviour
{
    public const string QueueLoopModeId = "queue_loop";
    public const string SingleArticleLoopModeId = "single_article_loop";

    [Header("控制器")]
    [SerializeField]
    [Tooltip("用于接收 Control+上下方向键和打字模式按钮请求。填写后会自动订阅其 C# 事件。")]
    private GameplayController gameplayController;

    [SerializeField]
    [Tooltip("文章完成后，由本组件通知它切换下一篇或重新加载当前文章。")]
    private ArticleQueueController articleQueueController;

    [Header("当前模式")]
    [SerializeField]
    [Tooltip("默认模式：按文章队列顺序练习，最后一篇完成后回到第一篇。")]
    private TypingModeKind defaultMode = TypingModeKind.QueueLoop;


    [Header("Inspector 事件")]
    [SerializeField]
    private TypingModeChangedEvent onTypingModeChanged = new TypingModeChangedEvent();

    private GameplayController _subscribedGameplayController;
    private TypingModeKind _currentMode;
    private bool _initialized;

    public TypingModeKind CurrentMode
    {
        get { EnsureInitialized(); return _currentMode; }
    }

    public string CurrentModeId
    {
        get { return GetModeId(CurrentMode); }
    }

    public string CurrentModeDisplayName
    {
        get { return GetModeDisplayName(CurrentMode); }
    }

    public bool IsQueueLoopMode
    {
        get { return CurrentMode == TypingModeKind.QueueLoop; }
    }

    public bool IsSingleArticleLoopMode
    {
        get { return CurrentMode == TypingModeKind.SingleArticleLoop; }
    }

    public event Action<string> TypingModeChanged;

    private void OnEnable()
    {
        SubscribeToGameplayController();
        InitializeCurrentMode();
    }

    private void Start()
    {
        SubscribeToGameplayController();
        InitializeCurrentMode();
    }

    private void OnDisable()
    {
        UnsubscribeFromGameplayController();
    }

    /// <summary>切换到另一种打字模式，供 GameplayController 和 UI 按钮调用。</summary>
    public void RequestNextTypingMode()
    {
        SetMode(CurrentMode == TypingModeKind.QueueLoop
            ? TypingModeKind.SingleArticleLoop
            : TypingModeKind.QueueLoop);
    }

    /// <summary>切换到另一种打字模式，供 GameplayController 和 UI 按钮调用。</summary>
    public void RequestPreviousTypingMode()
    {
        SetMode(CurrentMode == TypingModeKind.QueueLoop
            ? TypingModeKind.SingleArticleLoop
            : TypingModeKind.QueueLoop);
    }

    public void SelectNextTypingMode()
    {
        RequestNextTypingMode();
    }

    public void SelectPreviousTypingMode()
    {
        RequestPreviousTypingMode();
    }

    /// <summary>按模式 ID 选择模式：queue_loop 或 single_article_loop。</summary>
    public bool SetModeById(string modeId)
    {
        if (string.Equals(modeId, QueueLoopModeId, StringComparison.OrdinalIgnoreCase))
        {
            return SetMode(TypingModeKind.QueueLoop);
        }

        if (string.Equals(modeId, SingleArticleLoopModeId, StringComparison.OrdinalIgnoreCase))
        {
            return SetMode(TypingModeKind.SingleArticleLoop);
        }

        Debug.LogWarning("TypingModeController：未知模式 ID：" + modeId, this);
        return false;
    }

    /// <summary>按模式枚举设置当前模式。</summary>
    public bool SetMode(TypingModeKind mode)
    {
        EnsureInitialized();
        if (_currentMode == mode)
        {
            return false;
        }

        _currentMode = mode;
        NotifyModeChanged();
        return true;
    }

    /// <summary>
    /// 在 PracticeController 判定当前文章完成后调用。
    /// QueueLoop 会切换到下一篇，最后一篇完成后回到第一篇；
    /// SingleArticleLoop 会重新加载当前文章。
    /// </summary>
    public TypingArticleCompletionAction HandleCurrentArticleCompleted()
    {
        EnsureInitialized();
        if (articleQueueController == null)
        {
            Debug.LogWarning("TypingModeController：未绑定 ArticleQueueController，无法处理文章完成。", this);
            return TypingArticleCompletionAction.None;
        }

        if (CurrentMode == TypingModeKind.SingleArticleLoop)
        {
            return articleQueueController.RestartCurrentArticle()
                ? TypingArticleCompletionAction.RestartCurrentArticle
                : TypingArticleCompletionAction.None;
        }

        return articleQueueController.AdvanceAfterArticleCompleted()
            ? TypingArticleCompletionAction.MoveToNextArticle
            : TypingArticleCompletionAction.None;
    }

    private void InitializeCurrentMode()
    {
        if (_initialized)
        {
            return;
        }

        _currentMode = defaultMode;
        _initialized = true;
    }

    private void EnsureInitialized()
    {
        if (!_initialized)
        {
            InitializeCurrentMode();
        }
    }

    private void NotifyModeChanged()
    {
        string modeId = CurrentModeId;
        if (TypingModeChanged != null)
        {
            TypingModeChanged(modeId);
        }

        onTypingModeChanged.Invoke(modeId);
    }

    private static string GetModeId(TypingModeKind mode)
    {
        return mode == TypingModeKind.SingleArticleLoop
            ? SingleArticleLoopModeId
            : QueueLoopModeId;
    }

    private static string GetModeDisplayName(TypingModeKind mode)
    {
        return mode == TypingModeKind.SingleArticleLoop ? "单篇循环模式" : "默认队列循环模式";
    }

    private void SubscribeToGameplayController()
    {
        if (gameplayController == _subscribedGameplayController)
        {
            return;
        }

        UnsubscribeFromGameplayController();
        _subscribedGameplayController = gameplayController;
        if (_subscribedGameplayController == null)
        {
            return;
        }

        _subscribedGameplayController.NextTypingModeRequested += RequestNextTypingMode;
        _subscribedGameplayController.PreviousTypingModeRequested += RequestPreviousTypingMode;
    }

    private void UnsubscribeFromGameplayController()
    {
        if (_subscribedGameplayController != null)
        {
            _subscribedGameplayController.NextTypingModeRequested -= RequestNextTypingMode;
            _subscribedGameplayController.PreviousTypingModeRequested -= RequestPreviousTypingMode;
        }

        _subscribedGameplayController = null;
    }
}
