using System;
using System.Text;
using TMPro;
using UnityEngine;

/// <summary>
/// 当前待打文章列表的显示组件。
/// 
/// 本组件从 GameSessionContext 读取主菜单已选定的 articleIds 与 currentArticleIndex，
/// 再通过 ArticleRepository / ArticleCatalog 解析标题和作者，并以富文本高亮当前文章。
/// 字体、字号、对齐、区域尺寸与行距完全由绑定的 UGUI Text 组件在 Unity Inspector 中独立配置，不读取 ThemeCatalog。
/// </summary>
public sealed class TypingArticleList : MonoBehaviour
{
    [Header("数据来源")]
    [SerializeField]
    [Tooltip("文章仓库。若留空，将在运行时使用 ArticleRepository.Instance。")]
    private ArticleRepository articleRepository;

    [Header("显示区域")]
    [SerializeField]
    [Tooltip("用于呈现当前待打文章列表的 UGUI Text。字体、字号、对齐和行距在该 Text 组件中独立设置。")]
    private TextMeshProUGUI articleListText;

    [Header("独立列表样式")]
    [SerializeField]
    [Tooltip("当前文章行的富文本颜色。此颜色仅属于待打列表，不来自 ThemeCatalog。")]
    private Color currentArticleColor = new Color(1f, 0.83f, 0.42f, 1f);

    [SerializeField]
    [Tooltip("当前文章前缀，例如 > 。")]
    private string currentArticlePrefix = "> ";

    [SerializeField]
    [Tooltip("普通文章前缀，例如两个空格。")]
    private string normalArticlePrefix = "  ";

    [SerializeField]
    [Tooltip("每篇文章之间的分隔符，默认换行。")]
    private string itemSeparator = "\n";

    [SerializeField]
    [Tooltip("待打列表为空时显示的提示。")]
    private string emptyListMessage = "当前没有待打文章";

    [SerializeField]
    [Tooltip("待打列表中存在无法从文章目录解析的 ID 时显示的占位格式；{0} 会替换为文章 ID。")]
    private string unavailableArticleFormat = "《内容不可用：{0}》";

    private string _currentArticleId = string.Empty;
    private GameSessionContext _subscribedSession;

    private void Awake()
    {
        // 将旧版本默认的 ▶ 选中标记迁移为更容易被基础字体支持的 >。
        // 用户如果在 Inspector 中配置了其他自定义前缀，不会被覆盖。
        if (currentArticlePrefix == "▶ ")
        {
            currentArticlePrefix = "> ";
        }
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        if (currentArticlePrefix == "▶ ")
        {
            currentArticlePrefix = "> ";
        }
    }
#endif

    /// <summary>当前会话指向的文章 ID；无有效会话或索引越界时为空字符串。</summary>
    public string CurrentArticleId
    {
        get { return _currentArticleId; }
    }

    /// <summary>最后生成的显示文本；未绑定 Text 组件时返回空字符串。</summary>
    public string DisplayedListText
    {
        get { return articleListText == null ? string.Empty : articleListText.text ?? string.Empty; }
    }

    /// <summary>待打列表刷新完成时触发，参数为当前高亮的文章 ID。</summary>
    public event Action<string> ListRefreshed;

    private void OnEnable()
    {
        SubscribeToSession();
        ReloadFromCurrentSession();
    }

    private void Start()
    {
        // Covers the case where GameSessionContext belongs to a DontDestroyOnLoad object
        // whose Awake runs after this scene object is enabled.
        SubscribeToSession();
        ReloadFromCurrentSession();
    }

    private void OnDisable()
    {
        UnsubscribeFromSession();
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
        RefreshList();
    }

    /// <summary>
    /// 从当前 GameSessionContext 重新读取文章 ID 列表和索引，并刷新显示。
    /// 在进入打字页、上一篇/下一篇切换、重练或待打列表重建后调用。
    /// </summary>
    public void ReloadFromCurrentSession()
    {
        RefreshList();
    }

    /// <summary>
    /// 生成当前待打列表的多行富文本。文章标题和作者来自 ArticleCatalog；缺失目录项会安全显示占位文字。
    /// 本方法不修改 currentArticleIndex，也不加载文章正文。
    /// </summary>
    public void RefreshList()
    {
        TypingSessionConfig session = GameSessionContext.Instance == null
            ? null
            : GameSessionContext.Instance.CurrentSession;

        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            _currentArticleId = string.Empty;
            SetDisplayText(emptyListMessage ?? string.Empty);
            NotifyListRefreshed();
            return;
        }

        bool hasValidCurrentIndex = session.currentArticleIndex >= 0 &&
                                    session.currentArticleIndex < session.articleIds.Count;
        _currentArticleId = hasValidCurrentIndex
            ? session.articleIds[session.currentArticleIndex] ?? string.Empty
            : string.Empty;

        ArticleRepository repository = articleRepository != null ? articleRepository : ArticleRepository.Instance;
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < session.articleIds.Count; i++)
        {
            if (i > 0)
            {
                builder.Append(itemSeparator ?? string.Empty);
            }

            string articleId = session.articleIds[i] ?? string.Empty;
            bool isCurrent = hasValidCurrentIndex && i == session.currentArticleIndex;
            string itemText = BuildItemText(repository, articleId);
            AppendStyledItem(builder, itemText, isCurrent);
        }

        SetDisplayText(builder.ToString());
        NotifyListRefreshed();
    }

    private string BuildItemText(ArticleRepository repository, string articleId)
    {
        ArticleCatalogEntry entry;
        if (repository != null && repository.TryGetArticleEntry(articleId, out entry) && entry != null)
        {
            string safeTitle = EscapeRichText(entry.title);
            string safeAuthor = EscapeRichText(entry.authorName);
            if (string.IsNullOrEmpty(safeTitle))
            {
                safeTitle = EscapeRichText(articleId);
            }

            return string.IsNullOrEmpty(safeAuthor)
                ? "《" + safeTitle + "》"
                : "《" + safeTitle + "》— " + safeAuthor;
        }

        return string.Format(unavailableArticleFormat ?? "{0}", EscapeRichText(articleId));
    }

    private void AppendStyledItem(StringBuilder builder, string itemText, bool isCurrent)
    {
        if (!isCurrent)
        {
            builder.Append(normalArticlePrefix ?? string.Empty);
            builder.Append(itemText ?? string.Empty);
            return;
        }

        builder.Append("<color=#");
        builder.Append(ColorUtility.ToHtmlStringRGBA(currentArticleColor));
        builder.Append(">");
        builder.Append(currentArticlePrefix ?? string.Empty);
        builder.Append(itemText ?? string.Empty);
        builder.Append("</color>");
    }

    private void SetDisplayText(string content)
    {
        if (articleListText != null)
        {
            articleListText.text = content ?? string.Empty;
        }
    }

    private void NotifyListRefreshed()
    {
        if (ListRefreshed != null)
        {
            ListRefreshed(_currentArticleId);
        }
    }

    private static string EscapeRichText(string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            return string.Empty;
        }

        return value
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;");
    }
}
