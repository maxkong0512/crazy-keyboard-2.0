using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Layout2 已验证文字控制器。
/// 文章加载时一次性创建 Layout2 中的全部正文字符并隐藏；
/// 验证成功后只显示已经创建的字符对象，不在验证过程中创建新对象。
/// </summary>
[DisallowMultipleComponent]
public sealed class VerifiedTextLayout2Controller : MonoBehaviour
{
    [System.Serializable]
    private sealed class TestEntry
    {
        public int articleIndex;
        public string text;
    }

    [Header("文章与 Layout2")]
    [SerializeField] private ArticleData articleData;
    [SerializeField] private VerifiedTextLayout2Asset layout2;
    [SerializeField] private VerifiedTextLayoutCatalog layoutCatalog;
    [SerializeField] private bool autoSelectLayoutByArticle = true;
    [SerializeField] private RectTransform verifiedTextContainer;
    [SerializeField] private RectTransform verifiedTextGridContainer;
    [SerializeField] private bool buildOnAwake = true;

    [Header("手工测试")]
    [SerializeField] private TestEntry testSingle = new TestEntry { articleIndex = 0, text = "学" };
    [SerializeField] private List<TestEntry> testBatch = new List<TestEntry>();

    private readonly Dictionary<int, GameObject> _runtimeCharacters = new Dictionary<int, GameObject>();
    private readonly Dictionary<int, GameObject> _runtimeCells = new Dictionary<int, GameObject>();
    private readonly Dictionary<int, Coroutine> _animationCoroutines = new Dictionary<int, Coroutine>();
    private readonly Dictionary<int, RectTransform> _runtimeSentenceLines = new Dictionary<int, RectTransform>();

    private void Awake()
    {
        EnsureContainer();
        if (buildOnAwake)
        {
            BuildAllCharacters();
        }
    }

    private void EnsureContainer()
    {
        if (verifiedTextContainer == null)
        {
            verifiedTextContainer = transform as RectTransform;
        }
    }

    public void LoadArticle(ArticleData newArticleData, VerifiedTextLayout2Asset newLayout2)
    {
        articleData = newArticleData;
        layout2 = newLayout2;
        ResolveLayoutForArticle();
        BuildAllCharacters();
    }

    public void LoadArticle(ArticleData newArticleData)
    {
        articleData = newArticleData;
        ResolveLayoutForArticle();
        BuildAllCharacters();
    }

    private void ResolveLayoutForArticle()
    {
        if (!autoSelectLayoutByArticle || articleData == null || layoutCatalog == null)
        {
            return;
        }

        VerifiedTextLayout2Asset resolvedLayout;
        if (layoutCatalog.TryGetLayout(articleData.LayoutId, out resolvedLayout))
        {
            layout2 = resolvedLayout;
            return;
        }

        Debug.LogWarning(
            "VerifiedTextLayout2Controller：Layout Catalog 中没有找到 layoutId='" +
            articleData.LayoutId + "' 的 Layout2，继续使用 Inspector 中的回退 Layout2。",
            this);
    }

    [ContextMenu("建立整篇 Layout2 文字并隐藏")]
    public void BuildAllCharacters()
    {
        EnsureContainer();
        if (articleData == null)
        {
            Debug.LogWarning("VerifiedTextLayout2Controller：尚未设置 ArticleData，无法建立整篇文字。", this);
            return;
        }

        ResolveLayoutForArticle();
        if (layout2 == null)
        {
            Debug.LogWarning("VerifiedTextLayout2Controller：尚未设置 Layout2 资源，无法建立整篇文字。", this);
            return;
        }
        if (verifiedTextContainer == null)
        {
            Debug.LogWarning("VerifiedTextLayout2Controller：尚未设置已验证文字容器。", this);
            return;
        }

        ApplyHistoryContainerLayout();
        EnsureGridContainer();
        DestroyAllRuntimeCharacters();
        if (layout2.Mode != VerifiedTextLayout2Asset.LayoutMode.Manual)
        {
            BuildSentenceLineContainers();
        }
        IReadOnlyList<ArticleContentUnit> contentUnits = articleData.ContentUnits;
        if (contentUnits == null || contentUnits.Count == 0)
        {
            Debug.LogWarning("VerifiedTextLayout2Controller：ArticleData 没有 ContentUnits。", this);
            return;
        }

        int createdCount = 0;
        for (int i = 0; i < contentUnits.Count; i++)
        {
            ArticleContentUnit unit = contentUnits[i];
            if (unit == null || string.IsNullOrEmpty(unit.text))
            {
                continue;
            }
            if (!layout2.IncludePunctuation && !unit.isTypeable)
            {
                continue;
            }
            VerifiedTextLayout2Asset.CharacterLayout characterLayout = null;
            if (layout2.Mode == VerifiedTextLayout2Asset.LayoutMode.Manual && !layout2.TryGetCharacterLayout(unit.articleIndex, out characterLayout))
            {
                Debug.LogWarning($"VerifiedTextLayout2Controller：Layout2 中没有 articleIndex={unit.articleIndex} 的排版数据，已跳过“{unit.text}”。", this);
                continue;
            }

            RectTransform sentenceLine = layout2.Mode == VerifiedTextLayout2Asset.LayoutMode.Manual
                ? null
                : GetSentenceLine(unit.articleIndex);
            CreateHiddenCharacter(unit, characterLayout, sentenceLine);
            createdCount++;
        }

        ForceRebuildSentenceLayout();
        Debug.Log($"VerifiedTextLayout2Controller：已预建 {createdCount} 个历史文字对象，当前全部隐藏。文章：{articleData.ArticleId}", this);
    }

    [ContextMenu("隐藏全部已验证文字")]
    public void HideAllCharacters()
    {
        StopAllRevealAnimations();
        foreach (GameObject characterObject in _runtimeCharacters.Values)
        {
            if (characterObject == null)
            {
                continue;
            }
            CanvasGroup canvasGroup = characterObject.GetComponent<CanvasGroup>();
            RectTransform rectTransform = characterObject.GetComponent<RectTransform>();
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
            }
            if (rectTransform != null)
            {
                rectTransform.localScale = Vector3.one;
            }
        }
    }

    [ContextMenu("销毁全部已验证文字")]
    public void ClearAll()
    {
        StopAllRevealAnimations();
        DestroyAllRuntimeCharacters();
    }

    [ContextMenu("测试显示单个已验证字")]
    public void TestShowSingle()
    {
        if (testSingle == null)
        {
            Debug.LogWarning("VerifiedTextLayout2Controller：尚未设置测试字符。", this);
            return;
        }
        RevealCharacter(testSingle.articleIndex);
    }

    [ContextMenu("测试显示多个已验证字")]
    public void TestShowBatch()
    {
        if (testBatch == null || testBatch.Count == 0)
        {
            Debug.LogWarning("VerifiedTextLayout2Controller：尚未设置测试批次。", this);
            return;
        }
        for (int i = 0; i < testBatch.Count; i++)
        {
            TestEntry entry = testBatch[i];
            if (entry != null)
            {
                RevealCharacter(entry.articleIndex);
            }
        }
    }

    /// <summary>兼容旧调用方；正式显示内容来自预建对象，text 参数不再创建或覆盖对象。</summary>
    public void ShowVerifiedCharacter(int articleIndex, string text)
    {
        RevealCharacter(articleIndex);
    }

    public void ShowVerifiedCharacters(IList<int> articleIndices, IList<string> texts)
    {
        if (articleIndices == null)
        {
            return;
        }
        for (int i = 0; i < articleIndices.Count; i++)
        {
            RevealCharacter(articleIndices[i]);
        }
    }

    public void RevealCharacter(int articleIndex)
    {
        if (!_runtimeCharacters.TryGetValue(articleIndex, out GameObject characterObject) || characterObject == null)
        {
            Debug.LogWarning($"VerifiedTextLayout2Controller：articleIndex={articleIndex} 没有已预建的字符对象。请检查 ArticleData 与 Layout2 是否已加载。", this);
            return;
        }

        RectTransform rectTransform = characterObject.GetComponent<RectTransform>();
        CanvasGroup canvasGroup = characterObject.GetComponent<CanvasGroup>();
        if (rectTransform == null || canvasGroup == null)
        {
            Debug.LogWarning($"VerifiedTextLayout2Controller：articleIndex={articleIndex} 的预建对象缺少 RectTransform 或 CanvasGroup。", characterObject);
            return;
        }

        if (_animationCoroutines.TryGetValue(articleIndex, out Coroutine oldCoroutine) && oldCoroutine != null)
        {
            StopCoroutine(oldCoroutine);
        }
        _animationCoroutines[articleIndex] = StartCoroutine(PlayEnterAnimation(rectTransform, canvasGroup, articleIndex));
    }

    private void ApplyHistoryContainerLayout()
    {
        if (layout2 == null || verifiedTextContainer == null)
        {
            return;
        }

        verifiedTextContainer.sizeDelta = layout2.ContainerSize;
        verifiedTextContainer.anchoredPosition = layout2.ContainerAnchoredPosition;
    }

    private void EnsureGridContainer()
    {
        if (verifiedTextContainer == null || layout2 == null)
        {
            return;
        }

        if (verifiedTextGridContainer == null)
        {
            Transform existing = verifiedTextContainer.Find("VerifiedTextGrid");
            if (existing != null)
            {
                verifiedTextGridContainer = existing as RectTransform;
            }
        }

        if (verifiedTextGridContainer == null)
        {
            GameObject gridObject = new GameObject("VerifiedTextGrid", typeof(RectTransform));
            gridObject.transform.SetParent(verifiedTextContainer, false);
            verifiedTextGridContainer = gridObject.GetComponent<RectTransform>();
        }

        verifiedTextGridContainer.anchorMin = new Vector2(0.5f, 0.5f);
        verifiedTextGridContainer.anchorMax = new Vector2(0.5f, 0.5f);
        verifiedTextGridContainer.pivot = new Vector2(0.5f, 0.5f);
        verifiedTextGridContainer.anchoredPosition = layout2.CenterOffset;
        verifiedTextGridContainer.sizeDelta = layout2.ContainerSize;

        GridLayoutGroup oldGrid = verifiedTextGridContainer.GetComponent<GridLayoutGroup>();
        if (oldGrid != null)
        {
            oldGrid.enabled = false;
        }

        VerticalLayoutGroup linesLayout = verifiedTextGridContainer.GetComponent<VerticalLayoutGroup>();
        if (linesLayout == null)
        {
            linesLayout = verifiedTextGridContainer.gameObject.AddComponent<VerticalLayoutGroup>();
        }
        linesLayout.spacing = layout2.LineSpacing;
        linesLayout.padding = new RectOffset(Mathf.RoundToInt(layout2.HorizontalMargin), Mathf.RoundToInt(layout2.HorizontalMargin), Mathf.RoundToInt(layout2.VerticalMargin), Mathf.RoundToInt(layout2.VerticalMargin));
        linesLayout.childAlignment = layout2.CenterLayout ? TextAnchor.MiddleCenter : TextAnchor.UpperCenter;
        linesLayout.childControlWidth = false;
        linesLayout.childControlHeight = false;
        linesLayout.childForceExpandWidth = false;
        linesLayout.childForceExpandHeight = false;
    }

    private void BuildSentenceLineContainers()
    {
        _runtimeSentenceLines.Clear();
        if (verifiedTextGridContainer == null || articleData == null)
        {
            return;
        }

        IReadOnlyList<ArticleSentenceRange> sentences = articleData.Sentences;
        if (sentences == null || sentences.Count == 0)
        {
            CreateSentenceLine(-1, 0, int.MaxValue);
            return;
        }

        for (int i = 0; i < sentences.Count; i++)
        {
            ArticleSentenceRange sentence = sentences[i];
            if (sentence != null)
            {
                CreateSentenceLine(i, sentence.startArticleIndex, sentence.endArticleIndex);
            }
        }
    }

    private RectTransform CreateSentenceLine(int sentenceIndex, int startArticleIndex, int endArticleIndex)
    {
        GameObject lineObject = new GameObject(sentenceIndex >= 0 ? $"SentenceLine_{sentenceIndex}" : "SentenceLine_Fallback", typeof(RectTransform));
        lineObject.transform.SetParent(verifiedTextGridContainer, false);
        RectTransform lineRect = lineObject.GetComponent<RectTransform>();
        lineRect.anchorMin = new Vector2(0.5f, 0.5f);
        lineRect.anchorMax = new Vector2(0.5f, 0.5f);
        lineRect.pivot = new Vector2(0.5f, 0.5f);
        lineRect.sizeDelta = new Vector2(layout2.ContainerSize.x - layout2.HorizontalMargin * 2f, layout2.CharacterSlotSize.y);

        HorizontalLayoutGroup lineLayout = lineObject.AddComponent<HorizontalLayoutGroup>();
        lineLayout.spacing = layout2.CharacterSpacing;
        lineLayout.childAlignment = layout2.CenterLayout ? TextAnchor.MiddleCenter : GetStartAlignment();
        lineLayout.childControlWidth = false;
        lineLayout.childControlHeight = false;
        lineLayout.childForceExpandWidth = false;
        lineLayout.childForceExpandHeight = false;
        lineLayout.reverseArrangement = layout2.Direction == VerifiedTextLayout2Asset.ReadingDirection.RightToLeft;

        LayoutElement lineElement = lineObject.AddComponent<LayoutElement>();
        lineElement.minHeight = layout2.CharacterSlotSize.y;
        lineElement.preferredHeight = layout2.CharacterSlotSize.y;
        lineElement.minWidth = lineRect.sizeDelta.x;
        lineElement.preferredWidth = lineRect.sizeDelta.x;
        _runtimeSentenceLines[sentenceIndex] = lineRect;
        return lineRect;
    }

    private RectTransform GetSentenceLine(int articleIndex)
    {
        if (articleData != null && articleData.Sentences != null)
        {
            for (int i = 0; i < articleData.Sentences.Count; i++)
            {
                ArticleSentenceRange sentence = articleData.Sentences[i];
                if (sentence != null && articleIndex >= sentence.startArticleIndex && articleIndex <= sentence.endArticleIndex && _runtimeSentenceLines.TryGetValue(i, out RectTransform line))
                {
                    return line;
                }
            }
        }
        _runtimeSentenceLines.TryGetValue(-1, out RectTransform fallback);
        return fallback;
    }

    private void ForceRebuildSentenceLayout()
    {
        if (verifiedTextGridContainer == null)
        {
            return;
        }
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(verifiedTextGridContainer);
        foreach (RectTransform line in _runtimeSentenceLines.Values)
        {
            if (line != null)
            {
                LayoutRebuilder.ForceRebuildLayoutImmediate(line);
            }
        }
    }

    private void ApplyRuntimeGridPlacements()
    {
        if (layout2 == null || articleData == null || layout2.Mode == VerifiedTextLayout2Asset.LayoutMode.Manual)
        {
            return;
        }

        List<VerifiedTextGridLayoutUtility.Placement> placements = VerifiedTextGridLayoutUtility.Calculate(layout2, articleData);
        for (int i = 0; i < placements.Count; i++)
        {
            VerifiedTextGridLayoutUtility.Placement placement = placements[i];
            if (!_runtimeCells.TryGetValue(placement.ArticleIndex, out GameObject cellObject) || cellObject == null)
            {
                continue;
            }

            RectTransform cellRect = cellObject.GetComponent<RectTransform>();
            if (cellRect == null)
            {
                continue;
            }

            cellRect.anchoredPosition = placement.Position;
            cellRect.sizeDelta = placement.Size;
            cellRect.localRotation = Quaternion.Euler(0f, 0f, placement.Rotation);
        }
    }

    private TextAnchor GetStartAlignment()
    {
        if (layout2 == null)
        {
            return TextAnchor.UpperLeft;
        }
        if (layout2.Direction == VerifiedTextLayout2Asset.ReadingDirection.RightToLeft)
        {
            return TextAnchor.UpperRight;
        }
        return TextAnchor.UpperLeft;
    }

    private int CalculateAutomaticColumns()
    {
        float available = layout2.ContainerSize.x - layout2.HorizontalMargin * 2f + layout2.CharacterSpacing;
        float step = Mathf.Max(1f, layout2.CharacterSlotSize.x + layout2.CharacterSpacing);
        return Mathf.Max(1, Mathf.FloorToInt(available / step));
    }

    private int CalculateAutomaticRows()
    {
        float available = layout2.ContainerSize.y - layout2.VerticalMargin * 2f + layout2.LineSpacing;
        float step = Mathf.Max(1f, layout2.CharacterSlotSize.y + layout2.LineSpacing);
        return Mathf.Max(1, Mathf.FloorToInt(available / step));
    }

    private GameObject CreateHiddenCharacter(ArticleContentUnit unit, VerifiedTextLayout2Asset.CharacterLayout characterLayout, RectTransform sentenceLine)
    {
        GameObject characterObject = new GameObject($"VerifiedCharacter_{unit.articleIndex}", typeof(RectTransform));
        characterObject.transform.SetParent(sentenceLine != null ? sentenceLine : verifiedTextGridContainer, false);

        RectTransform cellRect = characterObject.GetComponent<RectTransform>();
        cellRect.sizeDelta = layout2.CharacterSlotSize;
        cellRect.localRotation = Quaternion.identity;
        if (layout2.Mode == VerifiedTextLayout2Asset.LayoutMode.Manual && characterLayout != null)
        {
            cellRect.anchoredPosition = characterLayout.anchoredPosition;
            cellRect.sizeDelta = characterLayout.sizeDelta;
            cellRect.localRotation = Quaternion.Euler(0f, 0f, characterLayout.rotation);
        }

        GameObject visualObject = new GameObject("CharacterVisual", typeof(RectTransform), typeof(TextMeshProUGUI), typeof(CanvasGroup));
        visualObject.transform.SetParent(characterObject.transform, false);
        RectTransform visualRect = visualObject.GetComponent<RectTransform>();
        visualRect.anchorMin = new Vector2(0.5f, 0.5f);
        visualRect.anchorMax = new Vector2(0.5f, 0.5f);
        visualRect.pivot = new Vector2(0.5f, 0.5f);
        visualRect.anchoredPosition = Vector2.zero;
        visualRect.sizeDelta = layout2.Mode == VerifiedTextLayout2Asset.LayoutMode.Manual && characterLayout != null
            ? characterLayout.sizeDelta
            : layout2.CharacterSlotSize;

        TextMeshProUGUI textView = visualObject.GetComponent<TextMeshProUGUI>();
        CanvasGroup canvasGroup = visualObject.GetComponent<CanvasGroup>();
        textView.text = unit.text;
        textView.font = layout2.Font;
        textView.fontSize = layout2.FontSize;
        textView.color = layout2.TextColor;
        textView.alignment = TextAlignmentOptions.Center;
        textView.textWrappingMode = TextWrappingModes.NoWrap;
        textView.overflowMode = TextOverflowModes.Overflow;
        textView.raycastTarget = false;

        canvasGroup.alpha = 0f;
        _runtimeCharacters[unit.articleIndex] = visualObject;
        _runtimeCells[unit.articleIndex] = characterObject;
        return visualObject;
    }

    private IEnumerator PlayEnterAnimation(RectTransform characterRectTransform, CanvasGroup canvasGroup, int articleIndex)
    {
        float duration = layout2 == null ? 0f : layout2.AnimationDuration;
        VerifiedTextLayout2Asset.EnterAnimation animation = layout2 == null ? VerifiedTextLayout2Asset.EnterAnimation.None : layout2.Animation;
        float initialScale = layout2 == null ? 1f : layout2.InitialScale;
        Vector3 targetScale = Vector3.one;

        bool animateAlpha = animation == VerifiedTextLayout2Asset.EnterAnimation.FadeIn || animation == VerifiedTextLayout2Asset.EnterAnimation.FadeAndScaleIn;
        bool animateScale = animation == VerifiedTextLayout2Asset.EnterAnimation.ScaleIn || animation == VerifiedTextLayout2Asset.EnterAnimation.FadeAndScaleIn;

        if (duration <= 0f || animation == VerifiedTextLayout2Asset.EnterAnimation.None)
        {
            canvasGroup.alpha = 1f;
            characterRectTransform.localScale = targetScale;
            _animationCoroutines.Remove(articleIndex);
            yield break;
        }

        canvasGroup.alpha = animateAlpha ? 0f : 1f;
        characterRectTransform.localScale = animateScale ? targetScale * initialScale : targetScale;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            t = t * t * (3f - 2f * t);
            if (animateAlpha)
            {
                canvasGroup.alpha = t;
            }
            if (animateScale)
            {
                characterRectTransform.localScale = Vector3.Lerp(targetScale * initialScale, targetScale, t);
            }
            yield return null;
        }

        canvasGroup.alpha = 1f;
        characterRectTransform.localScale = targetScale;
        _animationCoroutines.Remove(articleIndex);
    }

    private void StopAllRevealAnimations()
    {
        foreach (Coroutine coroutine in _animationCoroutines.Values)
        {
            if (coroutine != null)
            {
                StopCoroutine(coroutine);
            }
        }
        _animationCoroutines.Clear();
    }

    private void DestroyAllRuntimeCharacters()
    {
        foreach (GameObject cellObject in _runtimeCells.Values)
        {
            if (cellObject != null)
            {
                Destroy(cellObject);
            }
        }

        foreach (RectTransform line in _runtimeSentenceLines.Values)
        {
            if (line != null)
            {
                Destroy(line.gameObject);
            }
        }

        _runtimeCells.Clear();
        _runtimeCharacters.Clear();
        _runtimeSentenceLines.Clear();
    }
}
