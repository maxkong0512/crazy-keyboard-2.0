using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class ArticleLayoutCharacter
{
    public int articleIndex;
    public Vector2 position;
    public Vector2 size = new Vector2(48f, 58f);
    public int order;
}

/// <summary>
/// 单篇文章的固定排版结果。坐标基于 baseWidth/baseHeight，运行时只做整体缩放。
/// </summary>
[CreateAssetMenu(fileName = "ArticleLayout", menuName = "Crazy Keyboard/Article Layout", order = 4)]
public sealed class ArticleLayoutAsset : ScriptableObject
{
    [Tooltip("对应 ArticleData.ArticleId。")]
    public string articleId;

    public ArticleTextFlowDirection flowDirection = ArticleTextFlowDirection.LeftToRight;
    [Min(1f)] public float baseWidth = 1200f;
    [Min(1f)] public float baseHeight = 800f;
    [Min(1f)] public float baseFontSize = 48f;

    [Tooltip("按固定排版顺序保存的文章字符位置。articleIndex 必须对应 ArticleData 的 articleIndex。")]
    public List<ArticleLayoutCharacter> characters = new List<ArticleLayoutCharacter>();

    public bool TryGetCharacter(int articleIndex, out ArticleLayoutCharacter character)
    {
        for (int i = 0; i < characters.Count; i++)
        {
            ArticleLayoutCharacter candidate = characters[i];
            if (candidate != null && candidate.articleIndex == articleIndex)
            {
                character = candidate;
                return true;
            }
        }

        character = null;
        return false;
    }
}
