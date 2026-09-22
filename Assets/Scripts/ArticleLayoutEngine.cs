using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 生成可保存的文章固定排版数据。该类不依赖场景对象，编辑器和运行时可共用。
/// </summary>
public static class ArticleLayoutEngine
{
    public static ArticleLayoutAssetData Build(string articleId, string text, ArticleStyleSnapshot style, float cellWidth, float cellHeight)
    {
        ArticleLayoutAssetData result = new ArticleLayoutAssetData
        {
            articleId = articleId ?? string.Empty,
            flowDirection = style == null ? ArticleTextFlowDirection.LeftToRight : style.flowDirection,
            baseFontSize = style == null ? 48f : Mathf.Max(1f, style.fontSize)
        };

        string source = text ?? string.Empty;
        float width = Mathf.Max(1f, cellWidth);
        float height = Mathf.Max(1f, cellHeight);
        ArticleTextFlowDirection direction = result.flowDirection;
        // LeftToRight：列内从上到下，Line Spacing 控制列与列之间的横向距离。
        // TopToBottom：行内从左到右，Line Spacing 控制行与行之间的纵向距离。
        float columnGap = style == null ? 0f : Mathf.Max(0f, direction == ArticleTextFlowDirection.LeftToRight ? style.lineSpacing : style.characterSpacing);
        float rowGap = style == null ? 0f : Mathf.Max(0f, direction == ArticleTextFlowDirection.TopToBottom ? style.lineSpacing : style.characterSpacing);
        float stepX = width + columnGap;
        float stepY = height + rowGap;
        int rowsPerColumn = style == null ? 1 : Mathf.Max(1, style.baseRowsPerColumn);
        int charactersPerRow = style == null ? 1 : Mathf.Max(1, style.baseCharactersPerRow);

        if (result.flowDirection == ArticleTextFlowDirection.LeftToRight)
        {
            int columns = Mathf.Max(1, Mathf.CeilToInt((float)Mathf.Max(1, source.Length) / rowsPerColumn));
            result.baseWidth = columns * width + Mathf.Max(0, columns - 1) * columnGap;
            result.baseHeight = rowsPerColumn * height + Mathf.Max(0, rowsPerColumn - 1) * rowGap;
            for (int index = 0; index < source.Length; index++)
            {
                int column = index / rowsPerColumn;
                int row = index % rowsPerColumn;
                result.characters.Add(CreateCharacter(index, row, column, index == source.Length - 1 || (index + 1) % rowsPerColumn == 0, column * stepX, -row * stepY, width, height));
            }
        }
        else
        {
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)Mathf.Max(1, source.Length) / charactersPerRow));
            result.baseWidth = charactersPerRow * width + Mathf.Max(0, charactersPerRow - 1) * columnGap;
            result.baseHeight = rows * height + Mathf.Max(0, rows - 1) * rowGap;
            for (int index = 0; index < source.Length; index++)
            {
                int row = index / charactersPerRow;
                int column = index % charactersPerRow;
                result.characters.Add(CreateCharacter(index, row, column, index == source.Length - 1 || (index + 1) % charactersPerRow == 0, column * stepX, -row * stepY, width, height));
            }
        }

        return result;
    }

    private static ArticleLayoutCharacterData CreateCharacter(int articleIndex, int lineIndex, int slotIndex, bool forceBreakAfter, float x, float y, float width, float height)
    {
        return new ArticleLayoutCharacterData
        {
            articleIndex = articleIndex,
            lineIndex = lineIndex,
            slotIndex = slotIndex,
            forceBreakAfter = forceBreakAfter,
            order = articleIndex,
            position = new Vector2(x, y),
            size = new Vector2(width, height)
        };
    }
}

[Serializable]
public sealed class ArticleLayoutAssetData
{
    public string articleId;
    public ArticleTextFlowDirection flowDirection;
    public float baseWidth = 1200f;
    public float baseHeight = 800f;
    public float baseFontSize = 48f;
    public List<ArticleLayoutCharacterData> characters = new List<ArticleLayoutCharacterData>();
    public List<ArticleLayoutSpacingOverride> spacingOverrides = new List<ArticleLayoutSpacingOverride>();

    public void ApplySpacingOverrides()
    {
        if (spacingOverrides == null || spacingOverrides.Count == 0 || characters == null)
            return;

        for (int i = 0; i < spacingOverrides.Count; i++)
        {
            ArticleLayoutSpacingOverride spacing = spacingOverrides[i];
            if (spacing == null || spacing.extraSpacing == 0f) continue;
            float amount = spacing.extraSpacing;
            for (int j = 0; j < characters.Count; j++)
            {
                ArticleLayoutCharacterData character = characters[j];
                if (character == null || character.articleIndex <= spacing.afterArticleIndex) continue;
                if (flowDirection == ArticleTextFlowDirection.LeftToRight)
                    character.position.x += amount;
                else
                    character.position.y -= amount;
            }

            if (flowDirection == ArticleTextFlowDirection.LeftToRight)
                baseWidth += amount;
            else
                baseHeight += amount;
        }
    }
}

[Serializable]
public sealed class ArticleLayoutCharacterData
{
    public int articleIndex;
    public int lineIndex;
    public int slotIndex;
    public bool forceBreakAfter;
    public Vector2 position;
    public Vector2 size;
    public int order;
}

// End of file
