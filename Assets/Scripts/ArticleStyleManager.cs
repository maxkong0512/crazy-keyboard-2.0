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
        ApplyStyleForCurrentArticle();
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
        ArticleData articleData;
        ArticleRepository repository = articleRepository != null ? articleRepository : ArticleRepository.Instance;
        if (repository == null || !repository.TryLoadArticle(normalizedArticleId, out articleData))
        {
            NotifyStyleLoadFailed(normalizedArticleId);
            return false;
        }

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
        snapshot.articleId = articleData.ArticleId;
        _currentArticleId = normalizedArticleId;
        _currentStyle = snapshot;

        if (StyleChanged != null) StyleChanged(_currentStyle);
        if (!exactMatch)
        {
            Debug.Log("ArticleStyleManager：文章未配置专属样式，已使用默认样式：" + normalizedArticleId, this);
        }

        return true;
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
