using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SentenceFocusHistoryController : MonoBehaviour
{
    [SerializeField] private SentenceFocusArticleLoader articleLoader;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI authorText;
    [SerializeField] private RectTransform bodyContainer;
    [SerializeField] private Button previousPageButton;
    [SerializeField] private Button nextPageButton;
    [SerializeField] private bool buildOnStart = true;

    private readonly Dictionary<int, GameObject> _characters = new Dictionary<int, GameObject>();
    private readonly List<GameObject> _runtimeObjects = new List<GameObject>();
    private readonly List<GameObject> _pageObjects = new List<GameObject>();
    private readonly List<int> _pageLastTypeableIndices = new List<int>();
    private readonly Dictionary<int, int> _articleIndexToPage = new Dictionary<int, int>();
    private int _currentPage;
    private int _highestReachedPage;

    private void OnEnable()
    {
        if (articleLoader != null)
        {
            articleLoader.ArticleLoaded += HandleArticleLoaded;
        }

        if (previousPageButton != null)
        {
            previousPageButton.onClick.AddListener(ShowPreviousPage);
        }

        if (nextPageButton != null)
        {
            nextPageButton.onClick.AddListener(ShowNextPage);
        }

        UpdatePageButtonVisibility();
    }

    private void OnDisable()
    {
        if (articleLoader != null)
        {
            articleLoader.ArticleLoaded -= HandleArticleLoaded;
        }

        if (previousPageButton != null)
        {
            previousPageButton.onClick.RemoveListener(ShowPreviousPage);
        }

        if (nextPageButton != null)
        {
            nextPageButton.onClick.RemoveListener(ShowNextPage);
        }
    }

    private void Start()
    {
        if (buildOnStart && articleLoader != null && articleLoader.ArticleData != null)
        {
            if (articleLoader.Layout == null)
            {
                articleLoader.Load();
            }
            else
            {
                Build(articleLoader.ArticleData, articleLoader.Layout);
            }
        }
    }

    private void HandleArticleLoaded(SentenceFocusArticleData article, SentenceFocusLayoutAsset layout)
    {
        Build(article, layout);
    }

    public void Build(SentenceFocusArticleData article, SentenceFocusLayoutAsset layout)
    {
        ClearRuntimeObjects();
        if (article == null || layout == null)
        {
            return;
        }

        SentenceFocusDataFlowLogger.LogFlow(
            "HISTORY_LAYOUT_BUILD_BEGIN article=" + article.ArticleId +
            " layout=" + layout.LayoutId +
            " bodyRect=" + (bodyContainer != null ? bodyContainer.rect.size.ToString() : "<null>") +
            " bodySizeDelta=" + (bodyContainer != null ? bodyContainer.sizeDelta.ToString() : "<null>"));

        ApplySingleLineStyle(titleText, article.Title, layout.TitleStyle);
        string authorText = string.IsNullOrWhiteSpace(article.Dynasty)
            ? article.AuthorName
            : article.AuthorName + " · " + article.Dynasty;
        ApplySingleLineStyle(this.authorText, authorText, layout.AuthorStyle);

        if (bodyContainer == null)
        {
            return;
        }

        EnsureBodyLayout(layout);
        BuildBody(article, layout);
        ShowPage(0);
        SentenceFocusDataFlowLogger.LogFlow(
            "HISTORY_LAYOUT_BUILD_END pages=" + _pageObjects.Count +
            " characters=" + _characters.Count +
            " currentPage=" + _currentPage);
    }

    public void RevealCharacter(int articleIndex)
    {
        GameObject characterObject;
        if (!_characters.TryGetValue(articleIndex, out characterObject) || characterObject == null)
        {
            Debug.LogWarning("SentenceFocusHistoryController：没有找到 articleIndex=" + articleIndex, this);
            return;
        }

        CanvasGroup group = characterObject.GetComponent<CanvasGroup>();
        if (group == null)
        {
            group = characterObject.AddComponent<CanvasGroup>();
        }

        StartCoroutine(Reveal(group, characterObject.transform as RectTransform));

        if (_articleIndexToPage.TryGetValue(articleIndex, out int pageIndex) &&
            pageIndex == _currentPage &&
            pageIndex < _pageLastTypeableIndices.Count &&
            articleIndex == _pageLastTypeableIndices[pageIndex])
        {
            _highestReachedPage = Mathf.Max(_highestReachedPage, pageIndex + 1);
            ShowPage(pageIndex + 1);
        }
    }

    public void ShowPreviousPage()
    {
        ShowPage(_currentPage - 1);
    }

    public void ShowNextPage()
    {
        ShowPage(_currentPage + 1);
    }

    /// <summary>
    /// 键盘输入使用的上一页入口，行为等价于点击当前可见的上一页按钮。
    /// </summary>
    public void RequestPreviousPage()
    {
        if (previousPageButton != null &&
            (!previousPageButton.gameObject.activeInHierarchy || !previousPageButton.interactable)) return;
        ShowPreviousPage();
    }

    /// <summary>
    /// 键盘输入使用的下一页入口，行为等价于点击当前可见的下一页按钮。
    /// </summary>
    public void RequestNextPage()
    {
        if (nextPageButton != null &&
            (!nextPageButton.gameObject.activeInHierarchy || !nextPageButton.interactable)) return;
        ShowNextPage();
    }

    public void ShowPageForArticleIndex(int articleIndex)
    {
        if (_articleIndexToPage.TryGetValue(articleIndex, out int pageIndex))
        {
            ShowPage(pageIndex);
        }
    }

    private IEnumerator Reveal(CanvasGroup group, RectTransform rectTransform)
    {
        float duration = articleLoader != null && articleLoader.Layout != null
            ? articleLoader.Layout.AnimationDuration
            : 0.24f;
        float startScale = articleLoader != null && articleLoader.Layout != null
            ? articleLoader.Layout.InitialScale
            : 0.7f;
        float elapsed = 0f;
        rectTransform.localScale = Vector3.one * startScale;

        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = duration <= 0f ? 1f : Mathf.Clamp01(elapsed / duration);
            group.alpha = t;
            rectTransform.localScale = Vector3.LerpUnclamped(Vector3.one * startScale, Vector3.one, t);
            yield return null;
        }

        group.alpha = 1f;
        rectTransform.localScale = Vector3.one;
    }

    private void EnsureBodyLayout(SentenceFocusLayoutAsset layout)
    {
        if (bodyContainer == null)
        {
            return;
        }

        VerticalLayoutGroup bodyLayout = bodyContainer.GetComponent<VerticalLayoutGroup>();
        if (bodyLayout != null)
        {
            bodyLayout.enabled = false;
        }
    }

    private void BuildBody(SentenceFocusArticleData article, SentenceFocusLayoutAsset layout)
    {
        IReadOnlyList<SentenceFocusSentenceRange> sentences = article.Sentences;
        if (sentences == null || sentences.Count == 0)
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        float pageWidth = GetBodyWidth();
        float pageHeight = GetBodyHeight();
        int linesPerPage = CalculateLinesPerPage(layout, pageHeight);
        SentenceFocusDataFlowLogger.LogFlow(
            "HISTORY_LAYOUT_METRICS bodyWidth=" + pageWidth.ToString("F2") +
            " bodyHeight=" + pageHeight.ToString("F2") +
            " lineHeight=" + layout.LineHeight.ToString("F2") +
            " sentenceSpacing=" + layout.SentenceSpacing.ToString("F2") +
            " linesPerPage=" + linesPerPage +
            " breakLineBySentence=" + layout.BreakLineBySentence);

        if (!layout.BreakLineBySentence)
        {
            BuildContinuousLines(article, layout, pageWidth, pageHeight, linesPerPage);
            return;
        }

        int builtSentenceCount = 0;
        for (int sentenceIndex = 0; sentenceIndex < sentences.Count; sentenceIndex++)
        {
            SentenceFocusSentenceRange sentence = sentences[sentenceIndex];
            if (sentence == null)
            {
                continue;
            }

            int pageIndex = builtSentenceCount / linesPerPage;
            int lineIndexInPage = builtSentenceCount % linesPerPage;
            RectTransform page = GetOrCreatePage(pageIndex, pageWidth, pageHeight);

            GameObject lineObject = new GameObject("SentenceLine_" + sentenceIndex, typeof(RectTransform));
            lineObject.transform.SetParent(page, false);
            _runtimeObjects.Add(lineObject);
            RectTransform line = lineObject.GetComponent<RectTransform>();
            LayoutElement lineElement = lineObject.AddComponent<LayoutElement>();
            float lineHeight = Mathf.Max(10f, layout.LineHeight);
            lineElement.minHeight = lineHeight;
            lineElement.preferredHeight = lineHeight;
            lineElement.minWidth = pageWidth;
            lineElement.preferredWidth = pageWidth;
            line.anchorMin = new Vector2(0.5f, 0.5f);
            line.anchorMax = new Vector2(0.5f, 0.5f);
            line.pivot = new Vector2(0.5f, 0.5f);
            line.sizeDelta = new Vector2(pageWidth, lineHeight);
            float lineY = pageHeight * 0.5f - lineHeight * 0.5f -
                lineIndexInPage * (lineHeight + Mathf.Max(0f, layout.SentenceSpacing));
            line.anchoredPosition = new Vector2(0f, lineY);
            SentenceFocusDataFlowLogger.LogFlow(
                "HISTORY_LAYOUT_LINE page=" + pageIndex +
                " line=" + lineIndexInPage +
                " sentence=" + sentenceIndex +
                " range=" + sentence.startArticleIndex + "-" + sentence.endArticleIndex +
                " pageRect=" + page.rect.size.ToString() +
                " lineRect=" + line.rect.size.ToString() +
                " lineAnchored=" + line.anchoredPosition.ToString());

            List<GameObject> lineCharacters = new List<GameObject>();
            for (int i = 0; i < article.ContentUnits.Count; i++)
            {
                SentenceFocusContentUnit unit = article.ContentUnits[i];
                if (unit == null || unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex)
                {
                    continue;
                }
                if (!layout.IncludePunctuation && !unit.isTypeable)
                {
                    continue;
                }

                GameObject characterObject = CreateCharacter(line, unit, layout.BodyStyle);
                if (characterObject != null)
                {
                    _characters[unit.articleIndex] = characterObject;
                    _articleIndexToPage[unit.articleIndex] = pageIndex;
                    if (unit.isTypeable)
                    {
                        _pageLastTypeableIndices[pageIndex] = unit.articleIndex;
                    }
                    _runtimeObjects.Add(characterObject);
                    lineCharacters.Add(characterObject);
                    RectTransform characterRect = characterObject.transform as RectTransform;
                    LayoutElement characterElement = characterObject.GetComponent<LayoutElement>();
                    SentenceFocusDataFlowLogger.LogFlow(
                        "HISTORY_LAYOUT_CHAR_CREATE page=" + pageIndex +
                        " line=" + lineIndexInPage +
                        " articleIndex=" + unit.articleIndex +
                        " text=" + unit.text +
                        " preferredWidth=" + (characterElement != null ? characterElement.preferredWidth.ToString("F2") : "<null>") +
                        " rect=" + (characterRect != null ? characterRect.rect.size.ToString() : "<null>"));
                }
            }

            ArrangeLineCharacters(line, lineCharacters, layout.BodyStyle, pageWidth, pageIndex, lineIndexInPage);
            builtSentenceCount++;
        }
    }

    private void BuildContinuousLines(
        SentenceFocusArticleData article,
        SentenceFocusLayoutAsset layout,
        float pageWidth,
        float pageHeight,
        int linesPerPage)
    {
        List<GameObject> lineCharacters = new List<GameObject>();
        float currentWidth = 0f;
        float baseSpacing = layout.BodyStyle != null ? layout.BodyStyle.characterSpacing : layout.CharacterSpacing;
        int lineIndex = 0;
        int pageIndex = 0;
        GetOrCreatePage(pageIndex, pageWidth, pageHeight);

        for (int i = 0; i < article.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = article.ContentUnits[i];
            if (unit == null || (!layout.IncludePunctuation && !unit.isTypeable))
            {
                continue;
            }

            float preferredWidth = GetCharacterPreferredWidth(unit, layout.BodyStyle);
            float requiredWidth = lineCharacters.Count == 0
                ? preferredWidth
                : currentWidth + baseSpacing + preferredWidth;

            if (lineCharacters.Count > 0 && requiredWidth > pageWidth)
            {
                CreateAndArrangeContinuousLine(
                    lineCharacters, layout, pageWidth, pageHeight, pageIndex, lineIndex, linesPerPage);
                lineCharacters = new List<GameObject>();
                currentWidth = 0f;
                lineIndex++;
                if (lineIndex >= linesPerPage)
                {
                    pageIndex++;
                    lineIndex = 0;
                    GetOrCreatePage(pageIndex, pageWidth, pageHeight);
                }
            }

            GameObject characterObject = CreateCharacter(null, unit, layout.BodyStyle);
            if (characterObject == null)
            {
                continue;
            }

            _characters[unit.articleIndex] = characterObject;
            _articleIndexToPage[unit.articleIndex] = pageIndex;
            if (unit.isTypeable)
            {
                _pageLastTypeableIndices[pageIndex] = unit.articleIndex;
            }
            _runtimeObjects.Add(characterObject);
            lineCharacters.Add(characterObject);
            currentWidth = lineCharacters.Count == 1
                ? preferredWidth
                : currentWidth + baseSpacing + preferredWidth;
        }

        if (lineCharacters.Count > 0)
        {
            CreateAndArrangeContinuousLine(
                lineCharacters, layout, pageWidth, pageHeight, pageIndex, lineIndex, linesPerPage);
        }
    }

    private void CreateAndArrangeContinuousLine(
        List<GameObject> characters,
        SentenceFocusLayoutAsset layout,
        float pageWidth,
        float pageHeight,
        int pageIndex,
        int lineIndexInPage,
        int linesPerPage)
    {
        RectTransform page = GetOrCreatePage(pageIndex, pageWidth, pageHeight);
        GameObject lineObject = new GameObject("ContinuousLine_" + pageIndex + "_" + lineIndexInPage, typeof(RectTransform));
        lineObject.transform.SetParent(page, false);
        _runtimeObjects.Add(lineObject);

        RectTransform line = lineObject.GetComponent<RectTransform>();
        LayoutElement lineElement = lineObject.AddComponent<LayoutElement>();
        float lineHeight = Mathf.Max(10f, layout.LineHeight);
        lineElement.minHeight = lineHeight;
        lineElement.preferredHeight = lineHeight;
        lineElement.minWidth = pageWidth;
        lineElement.preferredWidth = pageWidth;
        line.anchorMin = new Vector2(0.5f, 0.5f);
        line.anchorMax = new Vector2(0.5f, 0.5f);
        line.pivot = new Vector2(0.5f, 0.5f);
        line.sizeDelta = new Vector2(pageWidth, lineHeight);
        line.anchoredPosition = new Vector2(
            0f,
            pageHeight * 0.5f - lineHeight * 0.5f -
            lineIndexInPage * (lineHeight + Mathf.Max(0f, layout.SentenceSpacing)));

        for (int i = 0; i < characters.Count; i++)
        {
            characters[i].transform.SetParent(line, false);
        }

        ArrangeLineCharacters(line, characters, layout.BodyStyle, pageWidth, pageIndex, lineIndexInPage);
        SentenceFocusDataFlowLogger.LogFlow(
            "HISTORY_LAYOUT_CONTINUOUS_LINE page=" + pageIndex +
            " line=" + lineIndexInPage +
            " characters=" + characters.Count +
            " linesPerPage=" + linesPerPage);
    }

    private static float GetCharacterPreferredWidth(
        SentenceFocusContentUnit unit,
        SentenceFocusLayoutAsset.TextStyle style)
    {
        if (unit == null || style == null || style.font == null)
        {
            return 1f;
        }

        TextMeshProUGUI measurement = new GameObject("HistoryCharacterMeasurement").AddComponent<TextMeshProUGUI>();
        measurement.font = style.font;
        measurement.fontSize = style.fontSize;
        measurement.characterSpacing = style.characterSpacing;
        measurement.textWrappingMode = TextWrappingModes.NoWrap;
        float width = Mathf.Max(1f, measurement.GetPreferredValues(unit.text, 0f, 0f).x);
        Object.Destroy(measurement.gameObject);
        return width;
    }

    private float GetBodyWidth()
    {
        if (bodyContainer == null)
        {
            return 1f;
        }

        float width = bodyContainer.rect.width;
        if (width <= 0f)
        {
            width = bodyContainer.sizeDelta.x;
        }
        if (width <= 0f && bodyContainer.parent is RectTransform parent)
        {
            width = parent.rect.width;
        }
        return Mathf.Max(1f, width);
    }

    private float GetBodyHeight()
    {
        if (bodyContainer == null)
        {
            return 1f;
        }

        float height = bodyContainer.rect.height;
        if (height <= 0f)
        {
            height = bodyContainer.sizeDelta.y;
        }
        if (height <= 0f && bodyContainer.parent is RectTransform parent)
        {
            height = parent.rect.height;
        }
        return Mathf.Max(1f, height);
    }

    private int CalculateLinesPerPage(SentenceFocusLayoutAsset layout, float pageHeight)
    {
        float lineHeight = Mathf.Max(10f, layout.LineHeight);
        float spacing = Mathf.Max(0f, layout.SentenceSpacing);
        return Mathf.Max(1, Mathf.FloorToInt((pageHeight + spacing) / (lineHeight + spacing)));
    }

    private RectTransform GetOrCreatePage(int pageIndex, float pageWidth, float pageHeight)
    {
        while (_pageObjects.Count <= pageIndex)
        {
            int newPageIndex = _pageObjects.Count;
            GameObject pageObject = new GameObject("HistoryPage_" + newPageIndex, typeof(RectTransform));
            pageObject.transform.SetParent(bodyContainer, false);

            RectTransform page = pageObject.GetComponent<RectTransform>();
            page.anchorMin = new Vector2(0.5f, 0.5f);
            page.anchorMax = new Vector2(0.5f, 0.5f);
            page.pivot = new Vector2(0.5f, 0.5f);
            page.sizeDelta = new Vector2(pageWidth, pageHeight);

            // 生成阶段必须保持页面 Active，否则隐藏页面中的 TMP 可能返回错误的
            // preferredWidth，导致后续页面字符宽度异常并发生重叠。
            pageObject.SetActive(true);
            _pageObjects.Add(pageObject);
            _pageLastTypeableIndices.Add(-1);
            _runtimeObjects.Add(pageObject);
        }

        return _pageObjects[pageIndex].GetComponent<RectTransform>();
    }

    private void ShowPage(int pageIndex)
    {
        if (_pageObjects.Count == 0)
        {
            _currentPage = 0;
            UpdatePageButtonVisibility();
            return;
        }

        _currentPage = Mathf.Clamp(pageIndex, 0, _pageObjects.Count - 1);
        for (int i = 0; i < _pageObjects.Count; i++)
        {
            if (_pageObjects[i] != null)
            {
                _pageObjects[i].SetActive(i == _currentPage);
            }
        }

        UpdatePageButtonVisibility();
    }

    private void UpdatePageButtonVisibility()
    {
        bool hasMultiplePages = _pageObjects.Count > 1;

        if (previousPageButton != null)
        {
            previousPageButton.gameObject.SetActive(hasMultiplePages && _currentPage > 0);
        }

        if (nextPageButton != null)
        {
            nextPageButton.gameObject.SetActive(
                hasMultiplePages &&
                _currentPage < _highestReachedPage &&
                _currentPage < _pageObjects.Count - 1);
        }
    }

    private static void ArrangeLineCharacters(RectTransform line, List<GameObject> characters, SentenceFocusLayoutAsset.TextStyle style, float containerWidth, int pageIndex, int lineIndexInPage)
    {
        if (line == null || characters == null || characters.Count == 0 || style == null)
        {
            return;
        }

        float totalCharacterWidth = 0f;
        for (int i = 0; i < characters.Count; i++)
        {
            LayoutElement element = characters[i] != null ? characters[i].GetComponent<LayoutElement>() : null;
            totalCharacterWidth += element != null ? element.preferredWidth : 0f;
        }

        float containerHeight = line.rect.height > 0f ? line.rect.height : style.fontSize * 1.25f;
        float baseSpacing = style.characterSpacing;
        float availableExtra = Mathf.Max(0f, containerWidth - totalCharacterWidth - baseSpacing * Mathf.Max(0, characters.Count - 1));
        bool distribute = HasHorizontal(style.alignment, TextAlignmentOptions.Justified) || HasHorizontal(style.alignment, TextAlignmentOptions.Flush);
        float spacing = distribute && characters.Count > 1
            ? baseSpacing + availableExtra / (characters.Count - 1)
            : baseSpacing;
        float lineWidth = totalCharacterWidth + spacing * Mathf.Max(0, characters.Count - 1);
        float cursor = CalculateStart(containerWidth, lineWidth, style.alignment);
        float y = CalculateVerticalOffset(containerHeight, style.fontSize, style.alignment);

        for (int i = 0; i < characters.Count; i++)
        {
            if (characters[i] == null)
            {
                continue;
            }

            RectTransform character = characters[i].transform as RectTransform;
            LayoutElement element = characters[i].GetComponent<LayoutElement>();
            float width = element != null ? element.preferredWidth : 0f;
            character.anchorMin = new Vector2(0.5f, 0.5f);
            character.anchorMax = new Vector2(0.5f, 0.5f);
            character.pivot = new Vector2(0.5f, 0.5f);
            character.anchoredPosition = new Vector2(cursor + width * 0.5f, y);
            SentenceFocusDataFlowLogger.LogFlow(
                "HISTORY_LAYOUT_CHAR_POS page=" + pageIndex +
                " line=" + lineIndexInPage +
                " object=" + characters[i].name +
                " width=" + width.ToString("F2") +
                " x=" + character.anchoredPosition.x.ToString("F2") +
                " y=" + character.anchoredPosition.y.ToString("F2") +
                " lineWidth=" + line.rect.width.ToString("F2") +
                " containerWidth=" + containerWidth.ToString("F2"));
            cursor += width + spacing;
        }
    }

    private static bool HasHorizontal(TextAlignmentOptions alignment, TextAlignmentOptions option)
    {
        // TextAlignmentOptions 是水平位与垂直位的组合值，必须先屏蔽垂直位。
        const int horizontalMask = 0x00FF;
        int alignmentBits = (int)alignment & horizontalMask;
        int optionBits = (int)option & horizontalMask;
        return (alignmentBits & optionBits) != 0;
    }

    private static float CalculateStart(float containerWidth, float lineWidth, TextAlignmentOptions alignment)
    {
        if (HasHorizontal(alignment, TextAlignmentOptions.Right))
        {
            return containerWidth * 0.5f - lineWidth;
        }
        if (HasHorizontal(alignment, TextAlignmentOptions.Left) || HasHorizontal(alignment, TextAlignmentOptions.Justified) || HasHorizontal(alignment, TextAlignmentOptions.Flush))
        {
            return -containerWidth * 0.5f;
        }
        return -lineWidth * 0.5f;
    }

    private static float CalculateVerticalOffset(float containerHeight, float fontSize, TextAlignmentOptions alignment)
    {
        const int verticalMask = 0x3F00;
        int verticalBits = (int)alignment & verticalMask;
        if (verticalBits == 0x0100) // Top
        {
            return containerHeight * 0.5f - fontSize * 0.625f;
        }
        if (verticalBits == 0x0400) // Bottom
        {
            return -containerHeight * 0.5f + fontSize * 0.625f;
        }
        // Middle、Baseline、Midline、Capline 使用当前行的稳定中线基准。
        return 0f;
    }

    private GameObject CreateCharacter(RectTransform parent, SentenceFocusContentUnit unit, SentenceFocusLayoutAsset.TextStyle style)
    {
        GameObject objectRoot = new GameObject("VerifiedCharacter_" + unit.articleIndex, typeof(RectTransform), typeof(CanvasGroup));
        objectRoot.transform.SetParent(parent, false);
        RectTransform rect = objectRoot.GetComponent<RectTransform>();
        LayoutElement element = objectRoot.AddComponent<LayoutElement>();
        element.ignoreLayout = true;

        if (style == null || style.font == null)
        {
            Debug.LogError("SentenceFocusHistoryController：正文样式没有设置中文 TMP Font Asset。", parent);
            Destroy(objectRoot);
            return null;
        }

        TextMeshProUGUI text = objectRoot.AddComponent<TextMeshProUGUI>();
        ApplyTextStyle(text, style);
        text.text = unit.text;
        // 外层控制器负责整行的对齐；单字 TMP 只使用稳定的左侧中线基准，避免二次偏移。
        text.alignment = TextAlignmentOptions.MidlineLeft;

        float preferredWidth = Mathf.Max(1f, text.GetPreferredValues(unit.text, 0f, 0f).x);
        element.minWidth = preferredWidth;
        element.preferredWidth = preferredWidth;
        element.minHeight = Mathf.Max(1f, style.fontSize * 1.25f);
        element.preferredHeight = element.minHeight;
        rect.sizeDelta = new Vector2(preferredWidth, element.preferredHeight);

        CanvasGroup group = objectRoot.GetComponent<CanvasGroup>();
        group.alpha = 0f;
        return objectRoot;
    }

    private void ApplySingleLineStyle(TextMeshProUGUI text, string value, SentenceFocusLayoutAsset.TextStyle style)
    {
        if (text == null || style == null)
        {
            return;
        }

        if (style.font == null)
        {
            Debug.LogError("SentenceFocusHistoryController：样式没有设置中文 TMP Font Asset。", text);
            text.text = string.Empty;
            return;
        }

        ApplyTextStyle(text, style);
        text.text = value ?? string.Empty;
        text.alignment = style.alignment;
    }

    private static void ApplyTextStyle(TextMeshProUGUI text, SentenceFocusLayoutAsset.TextStyle style)
    {
        if (text == null || style == null || style.font == null)
        {
            return;
        }

        text.font = style.font;
        text.fontSize = style.fontSize;
        text.color = style.color;
        text.characterSpacing = style.characterSpacing;
        text.lineSpacing = style.lineSpacing;
        text.alignment = style.alignment;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
    }

    private static TextAnchor ConvertAlignment(TextAlignmentOptions alignment)
    {
        if ((alignment & TextAlignmentOptions.Left) != 0) return TextAnchor.MiddleLeft;
        if ((alignment & TextAlignmentOptions.Right) != 0) return TextAnchor.MiddleRight;
        return TextAnchor.MiddleCenter;
    }

    private void ClearRuntimeObjects()
    {
        _characters.Clear();
        _pageObjects.Clear();
        _pageLastTypeableIndices.Clear();
        _articleIndexToPage.Clear();
        _currentPage = 0;
        _highestReachedPage = 0;
        for (int i = 0; i < _runtimeObjects.Count; i++)
        {
            if (_runtimeObjects[i] != null)
            {
                Destroy(_runtimeObjects[i]);
            }
        }
        _runtimeObjects.Clear();
    }
}
