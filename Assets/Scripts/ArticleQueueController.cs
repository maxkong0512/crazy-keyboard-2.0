using System;
using UnityEngine;
using UnityEngine.Events;

/// <summary>
/// 管理本次练习会话中的文章队列。
/// 
/// 主菜单负责通过 GameSessionContext.BeginTypingSession 写入 articleIds；
/// 本组件只读取该队列，响应 GameplayController 的上一篇/下一篇请求，
/// 更新 currentArticleIndex，并通知文章显示层重新加载当前文章。
/// </summary>
public sealed class ArticleQueueController : MonoBehaviour
{
    [Header("控制与显示")]
    [SerializeField]
    [Tooltip("用于接收 Control+左右方向键以及按钮发出的文章切换请求。填写后会自动订阅其 C# 事件；不要再把本组件重复绑定到 GameplayController 的同名 Inspector 事件。")]
    private GameplayController gameplayController;

    [SerializeField]
    [Tooltip("当前文章切换后重新加载正文的显示组件。")]
    private ArticleDisplaySession articleDisplaySession;

    [Header("队列规则")]
    [SerializeField]
    [Tooltip("到达队列首尾时是否循环切换。关闭时到边界后保持当前文章。")]
    private bool wrapAtQueueEnds;

    [Header("Inspector 事件")]
    [SerializeField]
    private UnityEvent<string> onCurrentArticleChanged = new UnityEvent<string>();

    private GameplayController _subscribedGameplayController;
    private GameSessionContext _subscribedSession;

    /// <summary>当前队列中的文章数量。</summary>
    public int ArticleCount
    {
        get
        {
            TypingSessionConfig session = GetCurrentSession();
            return session == null || session.articleIds == null ? 0 : session.articleIds.Count;
        }
    }

    /// <summary>当前文章在队列中的索引；没有有效会话时返回 -1。</summary>
    public int CurrentArticleIndex
    {
        get
        {
            TypingSessionConfig session = GetCurrentSession();
            if (session == null || session.articleIds == null || session.articleIds.Count == 0)
            {
                return -1;
            }

            return Mathf.Clamp(session.currentArticleIndex, 0, session.articleIds.Count - 1);
        }
    }

    /// <summary>当前文章 ID；没有有效会话时返回空字符串。</summary>
    public string CurrentArticleId
    {
        get
        {
            TypingSessionConfig session = GetCurrentSession();
            int index = CurrentArticleIndex;
            if (session == null || index < 0 || index >= session.articleIds.Count)
            {
                return string.Empty;
            }

            return session.articleIds[index] ?? string.Empty;
        }
    }

    /// <summary>供代码订阅当前文章变化。</summary>
    public event Action<string> CurrentArticleChanged;

    private void OnEnable()
    {
        SubscribeToGameplayController();
        SubscribeToSession();
    }

    private void Start()
    {
        // 场景物体启用顺序可能早于 DontDestroyOnLoad 的会话对象，Start 时再次尝试绑定。
        SubscribeToGameplayController();
        SubscribeToSession();
    }

    private void OnDisable()
    {
        UnsubscribeFromGameplayController();
        UnsubscribeFromSession();
    }

    /// <summary>响应 GameplayController 的“下一篇”请求。</summary>
    public void RequestNextArticle()
    {
        MoveArticle(1);
    }

    /// <summary>响应 GameplayController 的“上一篇”请求。</summary>
    public void RequestPreviousArticle()
    {
        MoveArticle(-1);
    }

    /// <summary>
    /// 直接跳转到队列中的指定索引。供文章列表点击或未来菜单使用。
    /// 索引超出范围时按当前队列规则处理。
    /// </summary>
    public bool SetCurrentArticleIndex(int requestedIndex)
    {
        TypingSessionConfig session = GetCurrentSession();
        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            Debug.LogWarning("ArticleQueueController：当前 GameSessionContext 没有可用文章队列。", this);
            return false;
        }

        int targetIndex = ResolveIndex(requestedIndex, session.articleIds.Count);
        if (targetIndex < 0 || targetIndex == session.currentArticleIndex)
        {
            return false;
        }

        GameSessionContext context = _subscribedSession != null ? _subscribedSession : GameSessionContext.Instance;
        if (context == null || !context.SetCurrentArticleIndex(targetIndex))
        {
            return false;
        }

        NotifyCurrentArticleChanged(session.articleIds[targetIndex]);
        return true;
    }

    /// <summary>
    /// 文章完成后切换到下一篇。此接口始终循环队列，最后一篇完成后回到第一篇，
    /// 不受 Inspector 中手动切换的 Wrap At Queue Ends 设置影响。
    /// </summary>
    public bool AdvanceAfterArticleCompleted()
    {
        TypingSessionConfig session = GetCurrentSession();
        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            Debug.LogWarning("ArticleQueueController：当前 GameSessionContext 没有可用文章队列。", this);
            return false;
        }

        int currentIndex = Mathf.Clamp(session.currentArticleIndex, 0, session.articleIds.Count - 1);
        int targetIndex = (currentIndex + 1) % session.articleIds.Count;
        GameSessionContext context = _subscribedSession != null ? _subscribedSession : GameSessionContext.Instance;
        if (context == null || !context.SetCurrentArticleIndex(targetIndex))
        {
            return false;
        }

        NotifyCurrentArticleChanged(session.articleIds[targetIndex]);
        return true;
    }

    /// <summary>单篇循环模式使用：重新读取会话中的当前文章，不改变队列索引。</summary>
    public bool RestartCurrentArticle()
    {
        return ReloadCurrentArticle();
    }

    /// <summary>重新读取会话中的当前文章，不改变队列索引。</summary>
    public bool ReloadCurrentArticle()
    {
        if (ArticleCount == 0 || CurrentArticleIndex < 0)
        {
            Debug.LogWarning("ArticleQueueController：无法重载文章，当前队列为空。", this);
            return false;
        }

        if (articleDisplaySession == null)
        {
            Debug.LogWarning("ArticleQueueController：未绑定 ArticleDisplaySession。", this);
            return false;
        }

        return articleDisplaySession.LoadCurrentArticleFromSession();
    }

    private void MoveArticle(int offset)
    {
        TypingSessionConfig session = GetCurrentSession();
        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            Debug.LogWarning("ArticleQueueController：当前 GameSessionContext 没有可用文章队列。", this);
            return;
        }

        int currentIndex = Mathf.Clamp(session.currentArticleIndex, 0, session.articleIds.Count - 1);
        int targetIndex = ResolveIndex(currentIndex + offset, session.articleIds.Count);
        if (targetIndex < 0 || targetIndex == currentIndex)
        {
            return;
        }

        GameSessionContext context = _subscribedSession != null ? _subscribedSession : GameSessionContext.Instance;
        if (context == null || !context.SetCurrentArticleIndex(targetIndex))
        {
            return;
        }

        NotifyCurrentArticleChanged(session.articleIds[targetIndex]);
    }

    private int ResolveIndex(int requestedIndex, int count)
    {
        if (count <= 0)
        {
            return -1;
        }

        if (requestedIndex >= 0 && requestedIndex < count)
        {
            return requestedIndex;
        }

        if (!wrapAtQueueEnds)
        {
            return -1;
        }

        int wrapped = requestedIndex % count;
        return wrapped < 0 ? wrapped + count : wrapped;
    }

    private void NotifyCurrentArticleChanged(string articleId)
    {
        string normalizedArticleId = articleId ?? string.Empty;

        if (articleDisplaySession != null)
        {
            articleDisplaySession.LoadCurrentArticleFromSession();
        }

        if (CurrentArticleChanged != null)
        {
            CurrentArticleChanged(normalizedArticleId);
        }

        onCurrentArticleChanged.Invoke(normalizedArticleId);
    }

    private TypingSessionConfig GetCurrentSession()
    {
        GameSessionContext session = _subscribedSession != null
            ? _subscribedSession
            : GameSessionContext.Instance;
        return session == null ? null : session.CurrentSession;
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

        _subscribedGameplayController.NextArticleRequested += RequestNextArticle;
        _subscribedGameplayController.PreviousArticleRequested += RequestPreviousArticle;
    }

    private void UnsubscribeFromGameplayController()
    {
        if (_subscribedGameplayController != null)
        {
            _subscribedGameplayController.NextArticleRequested -= RequestNextArticle;
            _subscribedGameplayController.PreviousArticleRequested -= RequestPreviousArticle;
        }

        _subscribedGameplayController = null;
    }

    private void SubscribeToSession()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (session == _subscribedSession)
        {
            return;
        }

        UnsubscribeFromSession();
        _subscribedSession = session;
    }

    private void UnsubscribeFromSession()
    {
        _subscribedSession = null;
    }
}
