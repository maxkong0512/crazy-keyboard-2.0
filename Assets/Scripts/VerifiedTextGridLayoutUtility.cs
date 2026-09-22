using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Layout2 的统一诗词排版算法。
/// 网格模式按 ArticleData.Sentences 分行；每句独立居中，句内字符使用统一字符槽。
/// Builder 与运行时控制器必须调用同一套算法。
/// </summary>
public static class VerifiedTextGridLayoutUtility
{
    public readonly struct Placement
    {
        public readonly int ArticleIndex;
        public readonly Vector2 Position;
        public readonly Vector2 Size;
        public readonly float Rotation;

        public Placement(int articleIndex, Vector2 position, Vector2 size, float rotation)
        {
            ArticleIndex = articleIndex;
            Position = position;
            Size = size;
            Rotation = rotation;
        }
    }

    private sealed class SentenceLine
    {
        public readonly List<ArticleContentUnit> Units = new List<ArticleContentUnit>();
    }

    public static List<Placement> Calculate(
        VerifiedTextLayout2Asset layout,
        ArticleData articleData)
    {
        var result = new List<Placement>();
        if (layout == null || articleData == null || articleData.ContentUnits == null)
        {
            return result;
        }

        List<SentenceLine> lines = BuildSentenceLines(layout, articleData);
        if (lines.Count == 0)
        {
            return result;
        }

        Vector2 slot = layout.CharacterSlotSize;
        if (slot.x <= 0f || slot.y <= 0f)
        {
            slot = new Vector2(80f, 80f);
        }

        if (layout.Mode == VerifiedTextLayout2Asset.LayoutMode.VerticalGrid)
        {
            CalculateVertical(layout, lines, slot, result);
        }
        else
        {
            CalculateHorizontal(layout, lines, slot, result);
        }

        return result;
    }

    private static List<SentenceLine> BuildSentenceLines(
        VerifiedTextLayout2Asset layout,
        ArticleData articleData)
    {
        var lines = new List<SentenceLine>();
        IReadOnlyList<ArticleSentenceRange> sentences = articleData.Sentences;

        if (sentences != null && sentences.Count > 0)
        {
            for (int sentenceIndex = 0; sentenceIndex < sentences.Count; sentenceIndex++)
            {
                ArticleSentenceRange sentence = sentences[sentenceIndex];
                if (sentence == null)
                {
                    continue;
                }

                var line = new SentenceLine();
                for (int i = 0; i < articleData.ContentUnits.Count; i++)
                {
                    ArticleContentUnit unit = articleData.ContentUnits[i];
                    if (unit == null || string.IsNullOrEmpty(unit.text))
                    {
                        continue;
                    }
                    if (unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex)
                    {
                        continue;
                    }
                    if (!layout.IncludePunctuation && !unit.isTypeable)
                    {
                        continue;
                    }
                    line.Units.Add(unit);
                }

                if (line.Units.Count > 0)
                {
                    lines.Add(line);
                }
            }

            return lines;
        }

        var fallback = new SentenceLine();
        for (int i = 0; i < articleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = articleData.ContentUnits[i];
            if (unit == null || string.IsNullOrEmpty(unit.text))
            {
                continue;
            }
            if (!layout.IncludePunctuation && !unit.isTypeable)
            {
                continue;
            }
            fallback.Units.Add(unit);
        }
        if (fallback.Units.Count > 0)
        {
            lines.Add(fallback);
        }
        return lines;
    }

    private static void CalculateHorizontal(
        VerifiedTextLayout2Asset layout,
        List<SentenceLine> lines,
        Vector2 slot,
        List<Placement> result)
    {
        float lineStep = slot.y + layout.LineSpacing;
        float totalHeight = lines.Count * slot.y + Mathf.Max(0, lines.Count - 1) * layout.LineSpacing;
        float top = layout.CenterLayout
            ? totalHeight * 0.5f - slot.y * 0.5f
            : layout.ContainerSize.y * 0.5f - layout.VerticalMargin - slot.y * 0.5f;

        for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
        {
            SentenceLine line = lines[lineIndex];
            float lineWidth = line.Units.Count * slot.x + Mathf.Max(0, line.Units.Count - 1) * layout.CharacterSpacing;
            float left = layout.CenterLayout
                ? -lineWidth * 0.5f + slot.x * 0.5f
                : -layout.ContainerSize.x * 0.5f + layout.HorizontalMargin + slot.x * 0.5f;
            float y = top - lineIndex * lineStep;

            for (int order = 0; order < line.Units.Count; order++)
            {
                int column = layout.Direction == VerifiedTextLayout2Asset.ReadingDirection.RightToLeft
                    ? line.Units.Count - 1 - order
                    : order;
                Vector2 position = new Vector2(
                    left + column * (slot.x + layout.CharacterSpacing),
                    y);
                result.Add(new Placement(line.Units[order].articleIndex, position, slot, 0f));
            }
        }
    }

    private static void CalculateVertical(
        VerifiedTextLayout2Asset layout,
        List<SentenceLine> lines,
        Vector2 slot,
        List<Placement> result)
    {
        float columnStep = slot.x + layout.LineSpacing;
        float totalWidth = lines.Count * slot.x + Mathf.Max(0, lines.Count - 1) * layout.LineSpacing;
        float left = layout.CenterLayout
            ? totalWidth * 0.5f - slot.x * 0.5f
            : layout.ContainerSize.x * 0.5f - layout.HorizontalMargin - slot.x * 0.5f;

        for (int lineIndex = 0; lineIndex < lines.Count; lineIndex++)
        {
            SentenceLine line = lines[lineIndex];
            float lineHeight = line.Units.Count * slot.y + Mathf.Max(0, line.Units.Count - 1) * layout.CharacterSpacing;
            float top = layout.CenterLayout
                ? lineHeight * 0.5f - slot.y * 0.5f
                : layout.ContainerSize.y * 0.5f - layout.VerticalMargin - slot.y * 0.5f;
            int column = layout.Direction == VerifiedTextLayout2Asset.ReadingDirection.RightToLeft
                ? lines.Count - 1 - lineIndex
                : lineIndex;
            float x = left - column * columnStep;

            for (int order = 0; order < line.Units.Count; order++)
            {
                int row = layout.Direction == VerifiedTextLayout2Asset.ReadingDirection.BottomToTop
                    ? line.Units.Count - 1 - order
                    : order;
                Vector2 position = new Vector2(
                    x,
                    top - row * (slot.y + layout.CharacterSpacing));
                result.Add(new Placement(line.Units[order].articleIndex, position, slot, 0f));
            }
        }
    }
}
