using System;
using UnityEngine;

/// <summary>
/// 根据当前文章加载专属 ArticleStyleDefinition，并生成 ArticleStyleSnapshot。
/// 第一阶段只负责样式查询和发布，不主动改写 ArticleDisplaySession。
/// </summary>
public sealed class ArticleStyleManager : MonoBehaviour
{
    [Header("样式数据")]
    [SerializeField] private ArticleStyleCatalog articleStyleCatalog;
    [SerializeField] private ArticleRepository articleRepository;

    [Header("可选默认文章")]
    [SerializeField] private string fallbackArticleId;

    private ArticleStyleSnapshot _currentStyle;
    private string _currentArticleId = string.Empty;
    private GameSessionContext _subscribedSession;

    public ArticleStyleSnapshot CurrentStyle
    {
        get { return _currentStyle; }
    }

    public string CurrentArticleId
    {
        get { return _currentArticleId; }
    }

    public event Action<ArticleStyleSnapshot> StyleChanged;
    public event Action<string> StyleLoadFailed;

    private void OnEnable()
    {
        SubscribeToSession();
        ApplyStyleForCurrentArticle();
    }

    private void OnDisable()
    {
        UnsubscribeFromSession();
    }

    public bool ApplyStyleForCurrentArticle()
    {
        string articleId = GetCurrentArticleId();
        if (string.IsNullOrWhiteSpace(articleId))
        {
            NotifyStyleLoadFailed(string.Empty);
            return false;
        }

        return ApplyStyleForArticle(articleId);
    }

    public bool ApplyStyleForArticle(string articleId)
    {
        if (string.IsNullOrWhiteSpace(articleId))
        {
            NotifyStyleLoadFailed(string.Empty);
            return false;
        }

        string normalizedArticleId = articleId.Trim();
        if (articleStyleCatalog == null)
        {
            Debug.LogWarning("ArticleStyleManager 未绑定 ArticleStyleCatalog。", this);
            NotifyStyleLoadFailed(normalizedArticleId);
            return false;
        }

        ArticleStyleDefinition definition;
        bool exactMatch = articleStyleCatalog.TryGetStyle(normalizedArticleId, out definition);
        if (definition == null)
        {
            NotifyStyleLoadFailed(normalizedArticleId);
            return false;
        }

        ArticleStyleSnapshot snapshot = new ArticleStyleSnapshot(definition);
        snapshot.articleId = normalizedArticleId;
        Debug.Log("ArticleStyleManager：articleId=" + normalizedArticleId +
            ", exactMatch=" + exactMatch +
            ", catalog=" + articleStyleCatalog.name +
            ", definitionId=" + (definition.articleId ?? "<null>") +
            ", layout=" + (snapshot.layoutAsset != null ? snapshot.layoutAsset.name : "<null>") +
            ", font=" + (snapshot.font != null ? snapshot.font.name : "<null>"), this);
        _currentArticleId = normalizedArticleId;
        _currentStyle = snapshot;

        if (StyleChanged != null) StyleChanged(_currentStyle);
        if (!exactMatch)
        {
            Debug.Log("ArticleStyleManager：文章未配置专属样式，已使用默认样式：" + normalizedArticleId, this);
        }

        return true;
    }

    private void SubscribeToSession()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (_subscribedSession == session) return;
        UnsubscribeFromSession();
        _subscribedSession = session;
        if (_subscribedSession != null)
        {
            _subscribedSession.SessionChanged += HandleSessionChanged;
        }
    }

    private void UnsubscribeFromSession()
    {
        if (_subscribedSession != null)
        {
            _subscribedSession.SessionChanged -= HandleSessionChanged;
        }
        _subscribedSession = null;
    }

    private void HandleSessionChanged()
    {
        ApplyStyleForCurrentArticle();
    }

    private string GetCurrentArticleId()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (session != null && session.CurrentSession != null &&
            session.CurrentSession.articleIds != null &&
            session.CurrentSession.currentArticleIndex >= 0 &&
            session.CurrentSession.currentArticleIndex < session.CurrentSession.articleIds.Count)
        {
            return session.CurrentSession.articleIds[session.CurrentSession.currentArticleIndex];
        }

        return fallbackArticleId;
    }

    private void NotifyStyleLoadFailed(string articleId)
    {
        if (StyleLoadFailed != null) StyleLoadFailed(articleId ?? string.Empty);
    }
}
