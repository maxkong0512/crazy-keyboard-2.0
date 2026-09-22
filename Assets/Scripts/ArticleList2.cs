using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 第二版文集文章列表。
///
/// 从 GameSession2 读取 collectionId 和 articleId，再从 ArticleCatalog 查询文集标题、
/// 文集内文章顺序以及每篇文章标题。显示顺序固定为：文集标题，然后是文章标题列表。
/// </summary>
public sealed class ArticleList2 : MonoBehaviour
{
    [Header("目录来源")]
    [Tooltip("请拖入 ArticleCatalog.asset。为空时会尝试使用 ArticleRepository.Instance.Catalog。")]
    [SerializeField] private ArticleCatalog articleCatalog;

    [Header("显示目标")]
    [Tooltip("用于显示当前文集标题的 TextMeshProUGUI。")]
    [SerializeField] private TMP_Text collectionTitleText;

    [Tooltip("用于显示文集内文章标题列表的 TextMeshProUGUI。")]
    [SerializeField] private TMP_Text articleListText;

    [Tooltip("当前 GameSession2.articleId 对应的文章前显示的标记。留空则不显示标记。")]
    [SerializeField] private string currentArticlePrefix = "> ";

    [Tooltip("启用后，组件启用时会自动从 GameSession2 刷新一次。")]
    [SerializeField] private bool refreshOnEnable = true;

    private string _currentCollectionTitle = string.Empty;
    private string _currentArticleTitle = string.Empty;
    private string _lastDisplayText = string.Empty;
    private GameSession2 _subscribedSession;

    /// <summary>当前查询到的文集标题。</summary>
    public string CurrentCollectionTitle
    {
        get { return _currentCollectionTitle; }
    }

    /// <summary>当前 GameSession2.articleId 对应的文章标题。</summary>
    public string CurrentArticleTitle
    {
        get { return _currentArticleTitle; }
    }

    /// <summary>最后一次生成的完整显示文本，顺序为文集标题后接文章标题。</summary>
    public string LastDisplayText
    {
        get { return _lastDisplayText; }
    }

    /// <summary>当列表刷新成功或失败时触发，参数为完整显示文本。</summary>
    public event Action<string> ListRefreshed;

    private void OnEnable()
    {
        SubscribeToSession();
        if (refreshOnEnable)
        {
            RefreshFromGameSession2();
        }
    }

    private void OnDisable()
    {
        UnsubscribeFromSession();
    }

    /// <summary>
    /// 从当前 GameSession2 读取文集 ID 和文章 ID，并更新配置的 TMP 文本。
    /// 菜单确认选择后可以直接调用此方法。
    /// </summary>
    public void RefreshFromGameSession2()
    {
        SubscribeToSession();

        GameSession2 session = GameSession2.Instance;
        if (session == null)
        {
            ApplyDisplay(string.Empty, string.Empty, "ArticleList2：未找到 GameSession2。请先创建并启用会话对象。", false);
            return;
        }

        ArticleCatalog catalog = ResolveCatalog();
        if (catalog == null)
        {
            ApplyDisplay(string.Empty, string.Empty, "ArticleList2：未找到 ArticleCatalog。请在 Inspector 中绑定目录资产。", false);
            return;
        }

        string collectionId = session.CollectionId;
        string selectedArticleId = session.ArticleId;
        ArticleCollectionCatalogEntry collection;
        if (!catalog.TryGetCollection(collectionId, out collection) || collection == null)
        {
            string missingCollectionText = "未找到文集：" + (collectionId ?? string.Empty);
            ApplyDisplay(missingCollectionText, string.Empty, missingCollectionText, false);
            return;
        }

        string collectionTitle = string.IsNullOrWhiteSpace(collection.title)
            ? collection.collectionId
            : collection.title.Trim();
        string articleTitlesText;
        string selectedArticleTitle;
        BuildArticleTitles(catalog, collection, selectedArticleId, out articleTitlesText, out selectedArticleTitle);
        string displayText = string.IsNullOrEmpty(articleTitlesText)
            ? collectionTitle
            : collectionTitle + "\n" + articleTitlesText;

        ApplyDisplay(collectionTitle, selectedArticleTitle, displayText, true);
    }

    /// <summary>
    /// 返回当前 GameSession2 对应的完整文本，不依赖 TMP 组件。
    /// 适合菜单或其他 UI 系统自行决定布局时调用。
    /// </summary>
    public string BuildDisplayText()
    {
        RefreshFromGameSession2();
        return _lastDisplayText;
    }

    /// <summary>清空当前绑定的显示目标和内部标题缓存。</summary>
    public void ClearDisplay()
    {
        _currentCollectionTitle = string.Empty;
        _currentArticleTitle = string.Empty;
        _lastDisplayText = string.Empty;
        if (collectionTitleText != null)
        {
            collectionTitleText.text = string.Empty;
        }
        if (articleListText != null)
        {
            articleListText.text = string.Empty;
        }
    }

    private void BuildArticleTitles(
        ArticleCatalog catalog,
        ArticleCollectionCatalogEntry collection,
        string selectedArticleId,
        out string articleTitlesText,
        out string selectedArticleTitle)
    {
        StringBuilder builder = new StringBuilder();
        selectedArticleTitle = string.Empty;
        List<string> articleIds = collection.articleIds;
        if (articleIds == null)
        {
            articleTitlesText = string.Empty;
            return;
        }

        for (int i = 0; i < articleIds.Count; i++)
        {
            string articleId = articleIds[i] == null ? string.Empty : articleIds[i].Trim();
            if (string.IsNullOrEmpty(articleId))
            {
                continue;
            }

            ArticleCatalogEntry article;
            if (!catalog.TryGetArticle(articleId, out article) || article == null)
            {
                Debug.LogWarning("ArticleList2：文集中的文章 ID 未在 ArticleCatalog 找到：" + articleId, this);
                continue;
            }

            string title = string.IsNullOrWhiteSpace(article.title)
                ? article.articleId
                : article.title.Trim();
            bool isSelected = string.Equals(article.articleId, selectedArticleId, StringComparison.Ordinal);
            if (isSelected)
            {
                selectedArticleTitle = title;
            }

            if (builder.Length > 0)
            {
                builder.Append("\n");
            }
            if (isSelected && !string.IsNullOrEmpty(currentArticlePrefix))
            {
                builder.Append(currentArticlePrefix);
            }
            builder.Append(title);
        }

        articleTitlesText = builder.ToString();
    }

    private void ApplyDisplay(string collectionTitle, string articleTitle, string displayText, bool success)
    {
        _currentCollectionTitle = collectionTitle ?? string.Empty;
        _currentArticleTitle = articleTitle ?? string.Empty;
        _lastDisplayText = displayText ?? string.Empty;

        if (collectionTitleText != null)
        {
            collectionTitleText.text = _currentCollectionTitle;
        }
        if (articleListText != null)
        {
            articleListText.text = success ? BuildArticleListTextFromDisplay(_lastDisplayText) : _lastDisplayText;
        }

        Action<string> handler = ListRefreshed;
        if (handler != null)
        {
            handler(_lastDisplayText);
        }
    }

    private string BuildArticleListTextFromDisplay(string displayText)
    {
        if (string.IsNullOrEmpty(displayText))
        {
            return string.Empty;
        }

        int separatorIndex = displayText.IndexOf('\n');
        return separatorIndex < 0 ? string.Empty : displayText.Substring(separatorIndex + 1);
    }

    private ArticleCatalog ResolveCatalog()
    {
        if (articleCatalog != null)
        {
            return articleCatalog;
        }

        ArticleRepository repository = ArticleRepository.Instance;
        return repository == null ? null : repository.Catalog;
    }

    private void SubscribeToSession()
    {
        GameSession2 session = GameSession2.Instance;
        if (session == null || session == _subscribedSession)
        {
            return;
        }

        UnsubscribeFromSession();
        _subscribedSession = session;
        _subscribedSession.SessionChanged += HandleSessionChanged;
    }

    private void UnsubscribeFromSession()
    {
        if (_subscribedSession != null)
        {
            _subscribedSession.SessionChanged -= HandleSessionChanged;
            _subscribedSession = null;
        }
    }

    private void HandleSessionChanged(string collectionId, string articleId, string userId)
    {
        RefreshFromGameSession2();
    }
}
