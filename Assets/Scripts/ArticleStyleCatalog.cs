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

    [Header("固定排版")]
    [Tooltip("可选。由排版预览工具生成的固定字符布局；为空时暂时回退到运行时排版。")]
    public ArticleLayoutAsset layoutAsset;

    [Header("正文字体")]
    public TMP_FontAsset font;

    [Min(1)]
    public int fontSize = 48;

    public ArticleTextFlowDirection flowDirection = ArticleTextFlowDirection.LeftToRight;
    public TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft;
    public float lineSpacing = 1f;

    [Header("排版间距")]
    [Min(0f)]
    public float columnSpacing = 1f;

    [Min(0f)]
    public float rowSpacing = 1f;

    [Min(0f)]
    public float safeMargin = 8f;

    [Header("固定排版基准")]
    [Min(0)] public int baseRowsPerColumn;
    [Min(0)] public int baseCharactersPerRow;

    [Header("正文颜色")]
    public Color normalTextColor = Color.white;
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
