using System;
using TMPro;
using UnityEngine;

/// <summary>
/// ArticleStyleCatalog 中的文章样式在运行时的只读快照。
/// ArticleDisplaySession 后续只接收该快照，不直接读取样式资源或 ThemeCatalog。
/// </summary>
[Serializable]
public sealed class ArticleStyleSnapshot
{
    public string articleId;
    public ArticleLayoutAsset layoutAsset;
    public TMP_FontAsset font;
    public int fontSize;
    public ArticleTextFlowDirection flowDirection;
    public TextAlignmentOptions alignment;
    public float lineSpacing;
    public float characterSpacing;
    public float columnSpacing;
    public float rowSpacing;
    public float safeMargin;
    public int baseRowsPerColumn;
    public int baseCharactersPerRow;
    public Color normalTextColor;
    public Color verifiedTextColor;

    public ArticleStyleSnapshot()
    {
        fontSize = 48;
        flowDirection = ArticleTextFlowDirection.LeftToRight;
        alignment = TextAlignmentOptions.TopLeft;
        lineSpacing = 1f;
        characterSpacing = 0f;
        columnSpacing = 1f;
        rowSpacing = 1f;
        safeMargin = 8f;
        normalTextColor = Color.white;
        verifiedTextColor = Color.green;
    }

    public ArticleStyleSnapshot(ArticleStyleDefinition definition)
        : this()
    {
        if (definition == null) return;

        articleId = definition.articleId;
        layoutAsset = definition.layoutAsset;
        // Article Style Catalog 是唯一的样式来源；Layout 仅提供固定几何数据。
        font = definition.font;
        fontSize = Mathf.Max(1, definition.fontSize);
        flowDirection = definition.flowDirection;
        alignment = definition.alignment;
        lineSpacing = Mathf.Max(0.1f, definition.lineSpacing);
        characterSpacing = Mathf.Max(0f, definition.characterSpacing);
        columnSpacing = Mathf.Max(0f, definition.columnSpacing);
        rowSpacing = Mathf.Max(0f, definition.rowSpacing);
        safeMargin = Mathf.Max(0f, definition.safeMargin);
        baseRowsPerColumn = Mathf.Max(0, definition.baseRowsPerColumn);
        baseCharactersPerRow = Mathf.Max(0, definition.baseCharactersPerRow);
        normalTextColor = definition.normalTextColor;
        verifiedTextColor = definition.verifiedTextColor;
    }
}
