using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[Serializable]
public sealed class ArticleLayoutSpacingOverride
{
    [Tooltip("在该 articleIndex 之后应用额外间距。")]
    public int afterArticleIndex;

    [Tooltip("额外间距，单位为布局坐标像素。")]
    public float extraSpacing;
}

[Serializable]
public sealed class ArticleLayoutCharacter
{
    public int articleIndex;
    public int lineIndex;
    public int slotIndex;
    public bool forceBreakAfter;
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
    [Tooltip("当前固定布局使用的 TMP 字体。为空时兼容回退到 ArticleStyleCatalog.font。")]
    public TMP_FontAsset font;
    [Min(1f)] public float baseWidth = 1200f;
    [Min(1f)] public float baseHeight = 800f;
    [Min(1f)] public float baseFontSize = 48f;

    [Tooltip("按固定排版顺序保存的文章字符位置。articleIndex 必须对应 ArticleData 的 articleIndex。")]
    public List<ArticleLayoutCharacter> characters = new List<ArticleLayoutCharacter>();

    [Tooltip("在指定 articleIndex 之后增加的额外间距，不改变文章正文和验证索引。")]
    public List<ArticleLayoutSpacingOverride> spacingOverrides = new List<ArticleLayoutSpacingOverride>();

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
