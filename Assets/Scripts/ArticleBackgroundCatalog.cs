using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>一套可覆盖主题默认背景的页面视觉资源。</summary>
[Serializable]
public sealed class BackgroundVisualOverride
{
    [Tooltip("要应用的背景图片。为空时清除当前背景 Sprite。")]
    public Sprite backgroundSprite;

    [Tooltip("要应用的背景动画。为空时清除当前背景 Animator Controller。")]
    public RuntimeAnimatorController backgroundAnimationController;

    [Tooltip("是否覆盖背景 Image 颜色。")]
    public bool overrideBackgroundColor;

    [Tooltip("overrideBackgroundColor 为 true 时使用的背景颜色。")]
    public Color backgroundColor = Color.white;
}

/// <summary>按稳定 articleId 应用的专属背景覆盖。</summary>
[Serializable]
public sealed class ArticleBackgroundOverride
{
    [Tooltip("文章目录中的 articleId。必须唯一。")]
    public string articleId;
    public BackgroundVisualOverride visual = new BackgroundVisualOverride();
}

/// <summary>按稳定 authorId 应用的作者背景覆盖。</summary>
[Serializable]
public sealed class AuthorBackgroundOverride
{
    [Tooltip("文章目录和单篇文章中的 authorId，例如 \"100001\" 或 UUID。必须唯一。")]
    public string authorId;
    public BackgroundVisualOverride visual = new BackgroundVisualOverride();
}

/// <summary>按稳定 collectionId 应用的集合背景覆盖。</summary>
[Serializable]
public sealed class CollectionBackgroundOverride
{
    [Tooltip("集合目录中的 collectionId。必须唯一。")]
    public string collectionId;
    public BackgroundVisualOverride visual = new BackgroundVisualOverride();
}

/// <summary>
/// 集合、文章与作者背景映射表。
/// 
/// 本资产只管理页面背景视觉覆盖，不保存主题选择、文章正文或文章元数据。
/// TypingPageThemeApplier 的优先级为：collectionId 覆盖 > articleId 专属覆盖 > authorId 覆盖 > defaultThemeId 默认背景。
/// </summary>
[CreateAssetMenu(fileName = "ArticleBackgroundCatalog", menuName = "Crazy Keyboard/Article Background Catalog", order = 2)]
public sealed class ArticleBackgroundCatalog : ScriptableObject
{
    [SerializeField]
    [Tooltip("按集合 ID 配置的共享背景；仅当本次练习来源为该集合时生效。")]
    private List<CollectionBackgroundOverride> collectionBackgrounds = new List<CollectionBackgroundOverride>();

    [SerializeField]
    [Tooltip("按文章 ID 配置的专属背景。")]
    private List<ArticleBackgroundOverride> articleBackgrounds = new List<ArticleBackgroundOverride>();

    [SerializeField]
    [Tooltip("按作者 ID 配置的共享背景。")]
    private List<AuthorBackgroundOverride> authorBackgrounds = new List<AuthorBackgroundOverride>();

    public IReadOnlyList<CollectionBackgroundOverride> CollectionBackgrounds { get { return collectionBackgrounds; } }
    public IReadOnlyList<ArticleBackgroundOverride> ArticleBackgrounds { get { return articleBackgrounds; } }
    public IReadOnlyList<AuthorBackgroundOverride> AuthorBackgrounds { get { return authorBackgrounds; } }

    public bool TryGetCollectionOverride(string collectionId, out BackgroundVisualOverride visual)
    {
        visual = null;
        if (string.IsNullOrWhiteSpace(collectionId)) return false;
        string id = collectionId.Trim();
        for (int i = 0; i < collectionBackgrounds.Count; i++)
        {
            CollectionBackgroundOverride candidate = collectionBackgrounds[i];
            if (candidate != null && candidate.visual != null &&
                string.Equals(candidate.collectionId, id, StringComparison.Ordinal))
            {
                visual = candidate.visual;
                return true;
            }
        }
        return false;
    }

    public bool TryGetArticleOverride(string articleId, out BackgroundVisualOverride visual)
    {
        visual = null;
        if (string.IsNullOrWhiteSpace(articleId)) return false;
        string id = articleId.Trim();
        for (int i = 0; i < articleBackgrounds.Count; i++)
        {
            ArticleBackgroundOverride candidate = articleBackgrounds[i];
            if (candidate != null && candidate.visual != null &&
                string.Equals(candidate.articleId, id, StringComparison.Ordinal))
            {
                visual = candidate.visual;
                return true;
            }
        }
        return false;
    }

    public bool TryGetAuthorOverride(string authorId, out BackgroundVisualOverride visual)
    {
        visual = null;
        if (string.IsNullOrWhiteSpace(authorId)) return false;
        string id = authorId.Trim();
        for (int i = 0; i < authorBackgrounds.Count; i++)
        {
            AuthorBackgroundOverride candidate = authorBackgrounds[i];
            if (candidate != null && candidate.visual != null &&
                string.Equals(candidate.authorId, id, StringComparison.Ordinal))
            {
                visual = candidate.visual;
                return true;
            }
        }
        return false;
    }
}
