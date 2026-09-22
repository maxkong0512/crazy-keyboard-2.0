using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

/// <summary>
/// 单篇文章中的最小内容单元。由内容编辑阶段填写；标准拼音必须是当前古文语境下的唯一读音。
/// 非可打单元通常表示标点；它会保留在正文中，但不应被文章预处理器传入 JudgeEngine。
/// </summary>
[Serializable]
public sealed class ArticleContentUnit
{
    [Tooltip("原文字符或词素，例如“明”或“，”。")]
    public string text;

    [Tooltip("该语境下的标准拼音；标点等不可打单元为空字符串。")]
    public string standardPinyin;

    [Tooltip("是否需要玩家输入。标点应设为 false。")]
    public bool isTypeable = true;

    [Tooltip("文章内稳定位置，从 0 开始。该索引必须与预处理器传给 JudgeEngine 的 articleIndex 一致。")]
    public int articleIndex;
}

/// <summary>文章朗读、版式或日后逐句高亮可使用的句子范围。</summary>
[Serializable]
public sealed class ArticleSentenceRange
{
    public int startArticleIndex;
    public int endArticleIndex;
    public string text;
}

/// <summary>
/// 单篇文章的完整内容资源。
/// 该资产保存正文与逐字拼音数据；ArticleCatalog 仅保存其地址，ArticleRepository 负责按文章 ID 装载它。
/// </summary>
[CreateAssetMenu(fileName = "ArticleData", menuName = "Crazy Keyboard/Article Data", order = 2)]
public sealed class ArticleData : ScriptableObject
{
    [SerializeField]
    [Tooltip("必须与 ArticleCatalogEntry.articleId 一致。")]
    private string articleId;

    [SerializeField]
    [Tooltip("作者唯一标识，例如 \"100001\"。应与 ArticleCatalogEntry.authorId 一致；建议使用数字字符串或 UUID。")]
    private string authorId;

    [SerializeField]
    [Tooltip("历史验证文字使用的布局 ID，例如 qiyan_jueju。当前句显示仍只依据 Sentences。")]
    private string layoutId = "qiyan_jueju";

    [SerializeField]
    [Tooltip("作者展示名称，例如李白。应与 ArticleCatalogEntry.authorName 一致。")]
    private string authorName;

    [SerializeField]
    [Tooltip("完整原文。为空时可由 contentUnits 按顺序拼接，用于内容编辑阶段的校验与显示回退。")]
    private string originalText;

    [SerializeField]
    [Tooltip("按文章原始顺序保存的字符/词素、标准拼音和位置索引。")]
    private List<ArticleContentUnit> contentUnits = new List<ArticleContentUnit>();

    [SerializeField]
    [Tooltip("可选句子范围，用于后续朗读、逐句高亮和版式控制。")]
    private List<ArticleSentenceRange> sentences = new List<ArticleSentenceRange>();

    /// <summary>该内容资源的文章 ID。</summary>
    public string ArticleId
    {
        get { return articleId; }
    }

    /// <summary>作者唯一标识；用于与文章目录及作者背景映射进行一致性校验。</summary>
    public string AuthorId
    {
        get { return authorId; }
    }

    /// <summary>文章历史验证文字使用的布局 ID；当前句布局不读取此字段。</summary>
    public string LayoutId
    {
        get { return string.IsNullOrWhiteSpace(layoutId) ? "qiyan_jueju" : layoutId.Trim(); }
    }

    /// <summary>作者展示名称；用于文章详情和内容导入后的人工核对。</summary>
    public string AuthorName
    {
        get { return authorName; }
    }

    /// <summary>完整正文；未直接填写时根据内容单元拼接。</summary>
    public string OriginalText
    {
        get { return string.IsNullOrEmpty(originalText) ? BuildTextFromUnits() : originalText; }
    }

    /// <summary>只读逐字内容数据，供预处理器和显示层读取。</summary>
    public IReadOnlyList<ArticleContentUnit> ContentUnits
    {
        get { return contentUnits; }
    }

    /// <summary>只读句子范围数据。</summary>
    public IReadOnlyList<ArticleSentenceRange> Sentences
    {
        get { return sentences; }
    }

    /// <summary>按文章原始索引查找对应的正文单元；不存在时返回 false。</summary>
    public bool TryGetUnitByArticleIndex(int targetArticleIndex, out ArticleContentUnit unit)
    {
        unit = null;
        for (int i = 0; i < contentUnits.Count; i++)
        {
            ArticleContentUnit candidate = contentUnits[i];
            if (candidate != null && candidate.articleIndex == targetArticleIndex)
            {
                unit = candidate;
                return true;
            }
        }

        return false;
    }

    private string BuildTextFromUnits()
    {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < contentUnits.Count; i++)
        {
            ArticleContentUnit unit = contentUnits[i];
            if (unit != null && !string.IsNullOrEmpty(unit.text))
            {
                builder.Append(unit.text);
            }
        }

        return builder.ToString();
    }
}
