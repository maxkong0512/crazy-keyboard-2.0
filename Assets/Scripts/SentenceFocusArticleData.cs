using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

[Serializable]
public sealed class SentenceFocusContentUnit
{
    public string text;
    public string standardPinyin;
    public bool isTypeable = true;
    public int articleIndex;
}

[Serializable]
public sealed class SentenceFocusSentenceRange
{
    public int startArticleIndex;
    public int endArticleIndex;
    public string text;
}

[CreateAssetMenu(
    fileName = "SentenceFocusArticleData",
    menuName = "Sentence Focus/Article Data")]
public sealed class SentenceFocusArticleData : ScriptableObject
{
    public const string DefaultLayoutId = "qiyan_jueju";

    [Header("文章信息")]
    [SerializeField] private string articleId;
    [SerializeField] private string title;
    [SerializeField] private string authorName;
    [SerializeField] private string dynasty;
    [SerializeField] private string layoutId = DefaultLayoutId;
    [SerializeField, TextArea] private string originalText;

    [Header("逐字数据")]
    [SerializeField] private List<SentenceFocusContentUnit> contentUnits = new List<SentenceFocusContentUnit>();

    [Header("句子范围")]
    [SerializeField] private List<SentenceFocusSentenceRange> sentences = new List<SentenceFocusSentenceRange>();

    public string ArticleId => articleId;
    public string Title => title;
    public string AuthorName => authorName;
    public string Dynasty => dynasty;
    public string LayoutId => string.IsNullOrWhiteSpace(layoutId) ? DefaultLayoutId : layoutId.Trim();
    public string OriginalText => string.IsNullOrEmpty(originalText) ? BuildTextFromUnits() : originalText;
    public IReadOnlyList<SentenceFocusContentUnit> ContentUnits => contentUnits;
    public IReadOnlyList<SentenceFocusSentenceRange> Sentences => sentences;

    public bool TryGetUnit(int articleIndex, out SentenceFocusContentUnit unit)
    {
        if (contentUnits != null)
        {
            for (int i = 0; i < contentUnits.Count; i++)
            {
                SentenceFocusContentUnit candidate = contentUnits[i];
                if (candidate != null && candidate.articleIndex == articleIndex)
                {
                    unit = candidate;
                    return true;
                }
            }
        }

        unit = null;
        return false;
    }

    public bool TryGetSentence(int sentenceIndex, out SentenceFocusSentenceRange sentence)
    {
        sentence = null;
        if (sentences == null || sentenceIndex < 0 || sentenceIndex >= sentences.Count)
        {
            return false;
        }

        sentence = sentences[sentenceIndex];
        return sentence != null;
    }

    private string BuildTextFromUnits()
    {
        StringBuilder builder = new StringBuilder();
        if (contentUnits == null)
        {
            return string.Empty;
        }

        for (int i = 0; i < contentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = contentUnits[i];
            if (unit != null && !string.IsNullOrEmpty(unit.text))
            {
                builder.Append(unit.text);
            }
        }

        return builder.ToString();
    }
}
