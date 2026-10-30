using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>当前打字页面背景的实际来源。</summary>
public enum TypingPageBackgroundSource
{
    None,
    DefaultThemeFallback,
    AuthorOverride,
    ArticleOverride,
    CollectionOverride
}

/// <summary>
/// 打字页面主题和文章背景应用器。
/// 
/// 当前 themeId 负责主题根对象等页面样式；页面背景始终先以 defaultThemeId 的背景为回退，
/// 再以当前 collectionId、articleId 和 authorId 查询 ArticleBackgroundCatalog 覆盖。优先级：集合 > 文章专属 > 作者共享 > 默认主题。
/// </summary>
public sealed class TypingPageThemeApplier : MonoBehaviour
{
    [Header("主题来源")]
    [SerializeField] private ThemeCatalog themeCatalog;
    [SerializeField] private string defaultThemeId;

    [Header("文章背景覆盖")]
    [SerializeField]
    [Tooltip("按 articleId / authorId 提供背景覆盖的目录资产。为空时仅使用主题默认背景。")]
    private ArticleBackgroundCatalog articleBackgroundCatalog;

    [SerializeField]
    [Tooltip("文章仓库。若留空，将使用 ArticleRepository.Instance 获取当前文章元数据。")]
    private ArticleRepository articleRepository;

    [Header("页面背景目标")]
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Animator backgroundAnimator;

    private GameSessionContext _subscribedSession;
    private ThemeDefinition _activeThemeDefinition;
    private string _appliedThemeId = string.Empty;
    private TypingPageBackgroundSource _backgroundSource = TypingPageBackgroundSource.None;

    public string AppliedThemeId { get { return _appliedThemeId; } }
    public TypingPageBackgroundSource BackgroundSource { get { return _backgroundSource; } }

    public event Action<string> ThemeApplied;
    public event Action<string> ThemeApplicationFailed;
    public event Action<TypingPageBackgroundSource> BackgroundApplied;

    private void OnEnable()
    {
        SubscribeToSession();
        ApplyThemeFromCurrentSession();
    }

    private void OnDisable()
    {
        UnsubscribeFromSession();
    }

    /// <summary>从当前会话读取 themeId，应用主题默认背景并继续解析当前文章背景覆盖。</summary>
    public void ApplyThemeFromCurrentSession()
    {
        string requestedThemeId = GameSessionContext.Instance == null ? string.Empty : GameSessionContext.Instance.CurrentThemeId;
        ApplyThemeById(requestedThemeId);
    }

    /// <summary>按主题 ID 应用页面主题。该方法不会修改会话中保存的主题选择。</summary>
    public bool ApplyThemeById(string requestedThemeId)
    {
        ThemeDefinition definition = FindThemeDefinition(requestedThemeId);
        if (definition == null) definition = FindThemeDefinition(defaultThemeId);
        if (definition == null)
        {
            _activeThemeDefinition = null;
            _appliedThemeId = string.Empty;
            _backgroundSource = TypingPageBackgroundSource.None;
            if (ThemeApplicationFailed != null) ThemeApplicationFailed(requestedThemeId ?? string.Empty);
            Debug.LogWarning("TypingPageThemeApplier 未找到有效主题，页面保留现有视觉状态。");
            return false;
        }

        _activeThemeDefinition = definition;
        _appliedThemeId = definition.themeId;
        ApplyThemePresentation(definition);
        RefreshBackgroundForCurrentArticle();
        if (ThemeApplied != null) ThemeApplied(_appliedThemeId);
        return true;
    }

    public bool ApplyNextBackground()
    {
        if (themeCatalog == null || themeCatalog.Themes == null || themeCatalog.Themes.Count == 0)
        {
            return false;
        }

        IReadOnlyList<ThemeDefinition> definitions = themeCatalog.Themes;
        int currentIndex = -1;
        for (int i = 0; i < definitions.Count; i++)
        {
            if (definitions[i] != null && definitions[i].themeId == _appliedThemeId)
            {
                currentIndex = i;
                break;
            }
        }

        for (int offset = 1; offset <= definitions.Count; offset++)
        {
            int candidateIndex = (currentIndex + offset) % definitions.Count;
            ThemeDefinition candidate = definitions[candidateIndex];
            if (candidate != null && !string.IsNullOrWhiteSpace(candidate.themeId))
            {
                if (GameSessionContext.Instance != null)
                {
                    GameSessionContext.Instance.SetThemeId(candidate.themeId);
                }
                else
                {
                    ApplyThemeById(candidate.themeId);
                }
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 根据 articleIds[currentArticleIndex] 重新解析背景覆盖。待打列表切换上一篇/下一篇后应调用本方法。
    /// 会安全回退到当前主题默认背景。
    /// </summary>
    public bool RefreshBackgroundForCurrentArticle()
    {
        if (_activeThemeDefinition == null)
        {
            return false;
        }

        ThemeDefinition defaultBackgroundTheme = FindThemeDefinition(defaultThemeId);
        if (defaultBackgroundTheme == null)
        {
            _backgroundSource = TypingPageBackgroundSource.None;
            Debug.LogWarning("TypingPageThemeApplier 未配置有效的 defaultThemeId，无法应用背景回退。");
            NotifyBackgroundApplied();
            return false;
        }

        ApplyThemeBackground(defaultBackgroundTheme);
        _backgroundSource = TypingPageBackgroundSource.DefaultThemeFallback;

        TypingSessionConfig session = GameSessionContext.Instance == null ? null : GameSessionContext.Instance.CurrentSession;
        if (articleBackgroundCatalog != null && session != null &&
            string.Equals(session.sourceType, "collection", StringComparison.OrdinalIgnoreCase) &&
            articleBackgroundCatalog.TryGetCollectionOverride(session.sourceId, out BackgroundVisualOverride collectionVisual))
        {
            ApplyBackgroundVisualOverride(collectionVisual);
            _backgroundSource = TypingPageBackgroundSource.CollectionOverride;
            NotifyBackgroundApplied();
            return true;
        }

        if (session == null || session.articleIds == null ||
            session.currentArticleIndex < 0 || session.currentArticleIndex >= session.articleIds.Count ||
            articleBackgroundCatalog == null)
        {
            NotifyBackgroundApplied();
            return true;
        }

        string articleId = session.articleIds[session.currentArticleIndex];
        BackgroundVisualOverride visual;
        if (articleBackgroundCatalog.TryGetArticleOverride(articleId, out visual))
        {
            ApplyBackgroundVisualOverride(visual);
            _backgroundSource = TypingPageBackgroundSource.ArticleOverride;
            NotifyBackgroundApplied();
            return true;
        }

        ArticleRepository repository = articleRepository != null ? articleRepository : ArticleRepository.Instance;
        ArticleCatalogEntry articleEntry;
        if (repository != null && repository.TryGetArticleEntry(articleId, out articleEntry) && articleEntry != null &&
            articleBackgroundCatalog.TryGetAuthorOverride(articleEntry.authorId, out visual))
        {
            ApplyBackgroundVisualOverride(visual);
            _backgroundSource = TypingPageBackgroundSource.AuthorOverride;
        }

        NotifyBackgroundApplied();
        return true;
    }

    /// <summary>应用当前所选主题的页面根对象；背景由 RefreshBackgroundForCurrentArticle 单独按固定优先级应用。</summary>
    private void ApplyThemePresentation(ThemeDefinition definition)
    {
        if (themeCatalog == null) return;
        IReadOnlyList<ThemeDefinition> definitions = themeCatalog.Themes;
        for (int i = 0; i < definitions.Count; i++)
        {
            ThemeDefinition candidate = definitions[i];
            if (candidate != null && candidate.themeRoot != null)
            {
                candidate.themeRoot.SetActive(candidate == definition);
            }
        }
    }

    private void ApplyThemeBackground(ThemeDefinition definition)
    {
        if (definition == null) return;
        if (backgroundImage != null)
        {
            backgroundImage.sprite = definition.backgroundSprite;
            backgroundImage.color = definition.overrideBackgroundColor ? definition.backgroundColor : Color.white;
        }
        ApplyAnimatorController(definition.backgroundAnimationController);
    }

    private void ApplyBackgroundVisualOverride(BackgroundVisualOverride visual)
    {
        if (visual == null) return;
        if (backgroundImage != null)
        {
            backgroundImage.sprite = visual.backgroundSprite;
            if (visual.overrideBackgroundColor) backgroundImage.color = visual.backgroundColor;
        }
        ApplyAnimatorController(visual.backgroundAnimationController);
    }

    private void ApplyAnimatorController(RuntimeAnimatorController controller)
    {
        if (backgroundAnimator == null) return;
        backgroundAnimator.runtimeAnimatorController = controller;
        if (controller != null)
        {
            backgroundAnimator.Rebind();
            backgroundAnimator.Update(0f);
        }
    }

    private void SubscribeToSession()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (session == _subscribedSession) return;
        UnsubscribeFromSession();
        _subscribedSession = session;
        if (_subscribedSession != null) _subscribedSession.ThemeIdChanged += HandleThemeIdChanged;
    }

    private void UnsubscribeFromSession()
    {
        if (_subscribedSession != null) _subscribedSession.ThemeIdChanged -= HandleThemeIdChanged;
        _subscribedSession = null;
    }

    private void HandleThemeIdChanged(string themeId)
    {
        ApplyThemeById(themeId);
    }

    private ThemeDefinition FindThemeDefinition(string themeId)
    {
        ThemeDefinition definition;
        return themeCatalog != null && themeCatalog.TryGetTheme(themeId, out definition) ? definition : null;
    }

    private void NotifyBackgroundApplied()
    {
        if (BackgroundApplied != null) BackgroundApplied(_backgroundSource);
    }
}
