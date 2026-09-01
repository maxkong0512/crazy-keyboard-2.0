using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 生成可保存的文章固定排版数据。该类不依赖场景对象，编辑器预览器和运行时可共用。
/// </summary>
public static class ArticleLayoutEngine
{
    public static ArticleLayoutAssetData Build(string articleId, string text, ArticleStyleSnapshot style, float cellWidth, float cellHeight)
    {
        ArticleLayoutAssetData result = new ArticleLayoutAssetData();
        result.articleId = articleId ?? string.Empty;
        result.flowDirection = style == null ? ArticleTextFlowDirection.LeftToRight : style.flowDirection;
        result.baseFontSize = style == null ? 48f : Mathf.Max(1f, style.fontSize);

        string source = text ?? string.Empty;
        float width = Mathf.Max(1f, cellWidth);
        float height = Mathf.Max(1f, cellHeight);
        int rowsPerColumn = style == null ? 1 : style.baseRowsPerColumn;
        int charactersPerRow = style == null ? 1 : style.baseCharactersPerRow;

        if (result.flowDirection == ArticleTextFlowDirection.LeftToRight)
        {
            rowsPerColumn = Mathf.Max(1, rowsPerColumn);
            int columns = Mathf.Max(1, Mathf.CeilToInt((float)Mathf.Max(1, source.Length) / rowsPerColumn));
            result.baseWidth = columns * width;
            result.baseHeight = rowsPerColumn * height;
            for (int index = 0; index < source.Length; index++)
            {
                int column = index / rowsPerColumn;
                int row = index % rowsPerColumn;
                result.characters.Add(new ArticleLayoutCharacterData
                {
                    articleIndex = index,
                    order = index,
                    position = new Vector2(column * width, -row * height),
                    size = new Vector2(width, height)
                });
            }
        }
        else
        {
            charactersPerRow = Mathf.Max(1, charactersPerRow);
            int rows = Mathf.Max(1, Mathf.CeilToInt((float)Mathf.Max(1, source.Length) / charactersPerRow));
            result.baseWidth = charactersPerRow * width;
            result.baseHeight = rows * height;
            for (int index = 0; index < source.Length; index++)
            {
                int row = index / charactersPerRow;
                int column = index % charactersPerRow;
                result.characters.Add(new ArticleLayoutCharacterData
                {
                    articleIndex = index,
                    order = index,
                    position = new Vector2(column * width, -row * height),
                    size = new Vector2(width, height)
                });
            }
        }

        return result;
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
}

[Serializable]
public sealed class ArticleLayoutCharacterData
{
    public int articleIndex;
    public Vector2 position;
    public Vector2 size;
    public int order;
}
