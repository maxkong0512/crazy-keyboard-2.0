using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>单篇文章的可编辑排版与正文视觉样式。</summary>
[Serializable]
public sealed class ArticleStyleDefinition
{
    [Tooltip("必须与 ArticleData.ArticleId 一致；空值仅用于默认样式。")]
    public string articleId;

    // 这些字段仍然保留并序列化，供 Article Layout Builder 写入、运行时读取；
    // 但不再作为 ArticleStyleCatalog Inspector 的直接编辑入口。
    [HideInInspector]
    public ArticleLayoutAsset layoutAsset;

    [HideInInspector]
    public TMP_FontAsset font;

    [HideInInspector]
    [Min(1)]
    public int fontSize = 48;

    [HideInInspector]
    public ArticleTextFlowDirection flowDirection = ArticleTextFlowDirection.LeftToRight;

    [HideInInspector]
    public TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft;

    [HideInInspector]
    public float lineSpacing = 1f;

    [HideInInspector]
    [Min(0f)]
    public float characterSpacing = 0f;

    [HideInInspector]
    [Min(0f)]
    public float columnSpacing = 1f;

    [HideInInspector]
    [Min(0f)]
    public float rowSpacing = 1f;

    [HideInInspector]
    [Min(0f)]
    public float safeMargin = 8f;

    [HideInInspector]
    [Min(0)]
    public int baseRowsPerColumn;

    [HideInInspector]
    [Min(0)]
    public int baseCharactersPerRow;

    [HideInInspector]
    public Color normalTextColor = Color.white;

    [HideInInspector]
    public Color verifiedTextColor = Color.green;
}

/// <summary>
/// 统一管理所有文章样式的 ScriptableObject 目录。
/// 第一阶段只提供资源和查询能力，不修改现有 ThemeCatalog 渲染链路。
/// </summary>
[CreateAssetMenu(fileName = "ArticleStyleCatalog", menuName = "Crazy Keyboard/Article Style Catalog", order = 3)]
public sealed class ArticleStyleCatalog : ScriptableObject
{
    [SerializeField]
    private List<ArticleStyleDefinition> styles = new List<ArticleStyleDefinition>();

    [SerializeField]
    private ArticleStyleDefinition defaultStyle = new ArticleStyleDefinition();

    public IReadOnlyList<ArticleStyleDefinition> Styles
    {
        get { return styles; }
    }

    /// <summary>仅供 Editor 工具写入文章样式；运行时请使用 Styles 查询。</summary>
    public List<ArticleStyleDefinition> EditableStyles
    {
        get { return styles; }
    }

    public ArticleStyleDefinition DefaultStyle
    {
        get { return defaultStyle; }
    }

    public bool TryGetStyle(string articleId, out ArticleStyleDefinition definition)
    {
        definition = null;
        if (!string.IsNullOrWhiteSpace(articleId))
        {
            string normalizedId = articleId.Trim();
            for (int i = 0; i < styles.Count; i++)
            {
                ArticleStyleDefinition candidate = styles[i];
                if (candidate != null && string.Equals(candidate.articleId, normalizedId, StringComparison.Ordinal))
                {
                    definition = candidate;
                    return true;
                }
            }
        }

        if (defaultStyle != null)
        {
            definition = defaultStyle;
            return false;
        }

        return false;
    }
}
