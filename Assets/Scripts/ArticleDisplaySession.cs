using System;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 显示经 JudgeEngine 判定通过的文章正文，并协调正文 ScrollRect。
/// 横向布局：字符从上到下填充，满列后向右延伸；竖向布局：字符从左到右填充，满行后向下延伸。
/// </summary>
public sealed class ArticleDisplaySession : MonoBehaviour
{
    [Header("数据来源")]
    [SerializeField] private ArticleRepository articleRepository;
    [SerializeField] private ThemeCatalog themeCatalog;
    [SerializeField] private ArticleStyleManager articleStyleManager;
    [SerializeField] private string defaultThemeId;

    [Header("正文显示文本")]
    [SerializeField] private TextMeshProUGUI horizontalArticleText;
    [SerializeField] private TextMeshProUGUI verticalArticleText;

    [Header("布局根对象")]
    [SerializeField]
    [Tooltip("横向布局的根 Panel，例如 Horizontal。横向模式启用，竖向模式关闭。")]
    private GameObject horizontalLayoutRoot;

    [SerializeField]
    [Tooltip("竖向布局的根 Panel，例如 Vertical。竖向模式启用，横向模式关闭。")]
    private GameObject verticalLayoutRoot;

    [Header("正文 ScrollRect")]
    [SerializeField] private ScrollRect horizontalScrollRect;
    [SerializeField] private ScrollRect verticalScrollRect;
    [SerializeField] private RectTransform horizontalContent;
    [SerializeField] private RectTransform verticalContent;
    [SerializeField] private float manualScrollStep = 0.15f;
    [SerializeField] private float lineHeightMultiplier = 1.2f;

    [Header("输入与统一控制")]
    [SerializeField] private KeyboardInputHandler keyboardInputHandler;
    [SerializeField] private GameplayController gameplayController;

    private readonly HashSet<string> _processedBatchIds = new HashSet<string>();
    private GameSessionContext _subscribedSession;
    private KeyboardInputHandler _subscribedInput;
    private GameplayController _subscribedGameplayController;
    private ArticleStyleManager _subscribedArticleStyleManager;
    private ArticleStyleSnapshot _currentArticleStyle;
    private ArticleData _currentArticleData;
    private string _currentArticleId = string.Empty;
    private string _loadedOriginalText = string.Empty;
    private string _approvedArticleText = string.Empty;
    private int _verifiedArticleCharacterCount;
    private Color _typingDisplayColor = Color.white;
    private Color _typingDisplayVerifiedColor = Color.green;
    private ArticleTextFlowDirection _activeFlowDirection = ArticleTextFlowDirection.LeftToRight;
    private int _horizontalRowsPerColumn = 1;
    private int _verticalCharactersPerRow = 1;
    private bool _layoutReady;

    public string CurrentArticleId { get { return _currentArticleId; } }
    public string LoadedOriginalText { get { return _loadedOriginalText; } }
    public string ApprovedArticleText { get { return _approvedArticleText; } }
    public ArticleTextFlowDirection ActiveFlowDirection { get { return _activeFlowDirection; } }
    public string PassedText
    {
        get
        {
            TMP_Text target = GetActiveText();
            return target == null ? string.Empty : target.text ?? string.Empty;
        }
    }

    public event Action<string> ArticleLoaded;
    public event Action<string> ArticleLoadFailed;
    public event Action<string> DisplayThemeApplied;
    public event Action<string> PassedTextChanged;

    private void OnEnable()
    {
        SubscribeToSession();
        SubscribeToInput();
        SubscribeToGameplayController();
        SubscribeToArticleStyleManager();
        ReloadFromCurrentSession();
    }

    private void OnDisable()
    {
        UnsubscribeFromSession();
        UnsubscribeFromInput();
        UnsubscribeFromGameplayController();
        UnsubscribeFromArticleStyleManager();
    }

    public bool ReloadFromCurrentSession()
    {
        ApplyDisplayThemeFromCurrentSession();
        if (articleStyleManager != null) articleStyleManager.ApplyStyleForCurrentArticle();
        return LoadCurrentArticleFromSession();
    }

    public bool LoadCurrentArticleFromSession()
    {
        TypingSessionConfig config = GameSessionContext.Instance == null ? null : GameSessionContext.Instance.CurrentSession;
        if (config == null || config.articleIds == null || config.currentArticleIndex < 0 || config.currentArticleIndex >= config.articleIds.Count)
        {
            ResetArticleDisplay();
            NotifyArticleLoadFailed(string.Empty);
            return false;
        }

        string articleId = config.articleIds[config.currentArticleIndex];
        ArticleRepository repository = articleRepository != null ? articleRepository : ArticleRepository.Instance;
        ArticleData articleData;
        if (repository == null || !repository.TryLoadArticle(articleId, out articleData))
        {
            ResetArticleDisplay();
            NotifyArticleLoadFailed(articleId ?? string.Empty);
            return false;
        }

        _currentArticleData = articleData;
        _currentArticleId = articleData.ArticleId;
        _loadedOriginalText = articleData.OriginalText;
        _approvedArticleText = string.Empty;
        _verifiedArticleCharacterCount = 0;
        _processedBatchIds.Clear();
        ResetScrollPositions();
        RenderApprovedArticleText(true);
        if (ArticleLoaded != null) ArticleLoaded(_currentArticleId);
        return true;
    }

    public void ApplyJudgeBatchResult(JudgeBatchResult batchResult)
    {
        if (batchResult == null || batchResult.characterResults == null) return;
        if (!string.IsNullOrEmpty(batchResult.batchId) && !_processedBatchIds.Add(batchResult.batchId)) return;

        string approvedText = BuildApprovedText(batchResult.characterResults);
        if (approvedText.Length == 0) return;
        _approvedArticleText += approvedText;
        _verifiedArticleCharacterCount = _approvedArticleText.Length;
        RenderApprovedArticleText(true);
    }

    public void ClearPassedText()
    {
        if (_approvedArticleText.Length == 0 && string.IsNullOrEmpty(PassedText)) return;
        _approvedArticleText = string.Empty;
        _verifiedArticleCharacterCount = 0;
        ResetScrollPositions();
        RenderApprovedArticleText(true);
    }

    /// <summary>
    /// 由 PracticeController 指定当前正文可见范围。用于逐句提前显示模式。
    /// </summary>
    public void SetDisplayedArticleText(string text, bool resetScroll)
    {
        SetDisplayedArticleText(text, text == null ? 0 : text.Length, resetScroll);
    }

    /// <summary>
    /// 设置当前可见正文，并指定其中前多少个原始文章字符已经验证通过。
    /// 在 SentencePreview 模式中，后续字符是当前句预览文字。
    /// </summary>
    public void SetDisplayedArticleText(string text, int verifiedCharacterCount, bool resetScroll)
    {
        _approvedArticleText = text ?? string.Empty;
        _verifiedArticleCharacterCount = Mathf.Clamp(verifiedCharacterCount, 0, _approvedArticleText.Length);
        if (resetScroll)
        {
            ResetScrollPositions();
        }

        RenderApprovedArticleText(true);
    }

    /// <summary>字母、Space、Backspace 输入活动发生时立即回到当前已打字位置。</summary>
    public void ReturnToTypingPosition()
    {
        RefreshLayoutAndScroll(false);
    }

    /// <summary>Gameplay 菜单关闭时由统一控制端调用：向文章阅读方向的上一段滚动。</summary>
    public void ScrollArticleUp()
    {
        ScrollActiveRect(-Mathf.Abs(manualScrollStep));
    }

    /// <summary>Gameplay 菜单关闭时由统一控制端调用：向文章阅读方向的下一段滚动。</summary>
    public void ScrollArticleDown()
    {
        ScrollActiveRect(Mathf.Abs(manualScrollStep));
    }

    public bool ApplyDisplayThemeFromCurrentSession()
    {
        string themeId = GameSessionContext.Instance == null ? string.Empty : GameSessionContext.Instance.CurrentThemeId;
        return ApplyDisplayThemeById(themeId);
    }

    public bool ApplyDisplayThemeById(string requestedThemeId)
    {
        ThemeDefinition definition = FindThemeDefinition(requestedThemeId) ?? FindThemeDefinition(defaultThemeId);
        if (definition == null)
        {
            Debug.LogWarning("ArticleDisplaySession 未找到有效正文主题，正文将保持自身样式并使用横排。");
            SetActiveFlowDirection(ArticleTextFlowDirection.LeftToRight);
            RenderApprovedArticleText(false);
            return false;
        }

        SetActiveFlowDirection(definition.articleTextFlowDirection);
        _typingDisplayColor = definition.typingDisplayColor;
        _typingDisplayVerifiedColor = definition.typingDisplayVerifiedColor;
        ApplyTextStyle(horizontalArticleText, definition);
        ApplyTextStyle(verticalArticleText, definition);
        RenderApprovedArticleText(false);
        if (DisplayThemeApplied != null) DisplayThemeApplied(definition.themeId);
        return true;
    }

    private void SetActiveFlowDirection(ArticleTextFlowDirection direction)
    {
        _activeFlowDirection = direction;
        bool vertical = direction == ArticleTextFlowDirection.TopToBottom;
        if (horizontalLayoutRoot != null) horizontalLayoutRoot.SetActive(!vertical);
        if (verticalLayoutRoot != null) verticalLayoutRoot.SetActive(vertical);
        if (horizontalArticleText != null) horizontalArticleText.gameObject.SetActive(!vertical);
        if (verticalArticleText != null) verticalArticleText.gameObject.SetActive(vertical);
        if (horizontalScrollRect != null) horizontalScrollRect.gameObject.SetActive(!vertical);
        if (verticalScrollRect != null) verticalScrollRect.gameObject.SetActive(vertical);
    }

    private static void ApplyTextStyle(TMP_Text target, ThemeDefinition definition)
    {
        if (target == null || definition == null) return;
        if (definition.typingDisplayFont != null) target.font = definition.typingDisplayFont;
        target.fontSize = Math.Max(1, definition.typingDisplayFontSize);
        target.color = definition.typingDisplayColor;
        target.alignment = definition.typingDisplayAlignment;
        target.lineSpacing = Math.Max(0.1f, definition.typingDisplayLineSpacing);
    }

    private void RenderApprovedArticleText(bool notify)
    {
        TMP_Text target = GetActiveText();
        if (target == null) return;

        _layoutReady = false;
        Canvas.ForceUpdateCanvases();
        if (_currentArticleStyle != null && _currentArticleStyle.layoutAsset != null)
        {
            RenderFixedLayout(target);
            ForceLayoutUpdate(target);
            UpdateFixedContentSize();
            _layoutReady = true;
            if (notify && PassedTextChanged != null) PassedTextChanged(target.text ?? string.Empty);
            return;
        }
        if (_activeFlowDirection == ArticleTextFlowDirection.LeftToRight)
        {
            ForceViewportLayout(horizontalScrollRect);
            _horizontalRowsPerColumn = CalculateRowsPerColumn();
            target.textWrappingMode = TextWrappingModes.NoWrap;
            target.overflowMode = TextOverflowModes.Overflow;
            // 横排正文必须从 Viewport 左上角开始，避免主题中的居中/贴边对齐
            // 造成第一列或首字符被 RectMask2D 截掉。
            target.alignment = TextAlignmentOptions.TopLeft;
            target.margin = new Vector4(8f, 8f, 8f, 8f);
            target.richText = true;
            target.text = FormatHorizontalColumns(_approvedArticleText, _horizontalRowsPerColumn, _verifiedArticleCharacterCount, _typingDisplayVerifiedColor);
        }
        else
        {
            ForceViewportLayout(verticalScrollRect);
            _verticalCharactersPerRow = CalculateCharactersPerRow();
            target.textWrappingMode = TextWrappingModes.NoWrap;
            target.overflowMode = TextOverflowModes.Overflow;
            target.alignment = TextAlignmentOptions.TopLeft;
            target.margin = new Vector4(8f, 8f, 8f, 8f);
            target.richText = true;
            target.text = FormatVerticalRows(_approvedArticleText, _verticalCharactersPerRow, _verifiedArticleCharacterCount, _typingDisplayVerifiedColor);
        }

        ForceLayoutUpdate(target);
        UpdateContentSize();
        _layoutReady = true;
        if (notify && PassedTextChanged != null) PassedTextChanged(target.text ?? string.Empty);
    }

    private void RenderFixedLayout(TMP_Text target)
    {
        ArticleLayoutAsset layout = _currentArticleStyle.layoutAsset;
        target.textWrappingMode = TextWrappingModes.NoWrap;
        target.overflowMode = TextOverflowModes.Overflow;
        target.alignment = TextAlignmentOptions.TopLeft;
        target.richText = true;
        target.margin = new Vector4(_currentArticleStyle.safeMargin, _currentArticleStyle.safeMargin, _currentArticleStyle.safeMargin, _currentArticleStyle.safeMargin);
        target.text = FormatFixedLayout(_approvedArticleText, layout, _verifiedArticleCharacterCount, _currentArticleStyle.verifiedTextColor);
    }

    private void UpdateFixedContentSize()
    {
        if (_currentArticleStyle == null || _currentArticleStyle.layoutAsset == null) return;
        ArticleLayoutAsset layout = _currentArticleStyle.layoutAsset;
        RectTransform content = _activeFlowDirection == ArticleTextFlowDirection.TopToBottom ? verticalContent : horizontalContent;
        TMP_Text text = GetActiveText();
        if (content == null || text == null) return;
        SetTopLeftLayout(content);
        SetTopLeftLayout(text.rectTransform);
        float width = Mathf.Max(GetViewportWidth(_activeFlowDirection == ArticleTextFlowDirection.TopToBottom ? verticalScrollRect : horizontalScrollRect), layout.baseWidth);
        float height = Mathf.Max(GetViewportHeight(_activeFlowDirection == ArticleTextFlowDirection.TopToBottom ? verticalScrollRect : horizontalScrollRect), layout.baseHeight);
        content.sizeDelta = new Vector2(width, height);
        text.rectTransform.sizeDelta = new Vector2(layout.baseWidth, layout.baseHeight);
        text.rectTransform.anchoredPosition = Vector2.zero;
    }

    private static string FormatFixedLayout(string text, ArticleLayoutAsset layout, int verifiedLength, Color verifiedColor)
    {
        if (layout == null || string.IsNullOrEmpty(text)) return string.Empty;
        int maxRow = 0;
        int maxColumn = 0;
        for (int i = 0; i < layout.characters.Count; i++)
        {
            ArticleLayoutCharacter item = layout.characters[i];
            if (item == null || item.articleIndex < 0 || item.articleIndex >= text.Length) continue;
            float height = Mathf.Max(1f, item.size.y);
            float width = Mathf.Max(1f, item.size.x);
            maxRow = Mathf.Max(maxRow, Mathf.RoundToInt(Mathf.Abs(item.position.y) / height));
            maxColumn = Mathf.Max(maxColumn, Mathf.RoundToInt(Mathf.Abs(item.position.x) / width));
        }

        StringBuilder[] rows = new StringBuilder[maxRow + 1];
        for (int row = 0; row < rows.Length; row++) rows[row] = new StringBuilder();
        string colorTag = ColorUtility.ToHtmlStringRGBA(verifiedColor);
        for (int row = 0; row <= maxRow; row++)
        {
            for (int column = 0; column <= maxColumn; column++)
            {
                ArticleLayoutCharacter match = null;
                for (int i = 0; i < layout.characters.Count; i++)
                {
                    ArticleLayoutCharacter item = layout.characters[i];
                    if (item == null || item.articleIndex < 0 || item.articleIndex >= text.Length) continue;
                    int itemRow = Mathf.RoundToInt(Mathf.Abs(item.position.y) / Mathf.Max(1f, item.size.y));
                    int itemColumn = Mathf.RoundToInt(Mathf.Abs(item.position.x) / Mathf.Max(1f, item.size.x));
                    if (itemRow == row && itemColumn == column) { match = item; break; }
                }
                if (column > 0) rows[row].Append('\u3000');
                if (match != null)
                {
                    AppendColoredCharacter(rows[row], text[match.articleIndex], match.articleIndex < verifiedLength, colorTag);
                }
            }
        }

        StringBuilder result = new StringBuilder();
        for (int row = 0; row < rows.Length; row++)
        {
            if (row > 0) result.Append('\n');
            result.Append(rows[row]);
        }
        return result.ToString();
    }

    private void RefreshLayoutAndScroll(bool notify)
    {
        RenderApprovedArticleText(notify);
        ReturnToTypingPositionAfterLayout();
    }

    private void ReturnToTypingPositionAfterLayout()
    {
        if (!_layoutReady) return;
        TMP_Text target = GetActiveText();
        if (target == null) return;
        ForceLayoutUpdate(target);

        int typedIndex = Mathf.Clamp(_approvedArticleText.Length, 0, Math.Max(0, target.textInfo.characterCount - 1));
        if (_activeFlowDirection == ArticleTextFlowDirection.LeftToRight && horizontalScrollRect != null)
        {
            int column = _horizontalRowsPerColumn <= 0 ? 0 : typedIndex / _horizontalRowsPerColumn;
            float contentWidth = GetContentWidth(horizontalContent, target);
            float viewportWidth = GetViewportWidth(horizontalScrollRect);
            float maxOffset = Mathf.Max(0f, contentWidth - viewportWidth);
            float cellWidth = _horizontalRowsPerColumn <= 0 ? target.fontSize : contentWidth / Mathf.Max(1, Mathf.CeilToInt((float)Math.Max(1, _approvedArticleText.Length) / _horizontalRowsPerColumn));
            horizontalScrollRect.horizontalNormalizedPosition = maxOffset <= 0f ? 0f : Mathf.Clamp01((column * cellWidth) / maxOffset);
        }
        else if (_activeFlowDirection == ArticleTextFlowDirection.TopToBottom && verticalScrollRect != null)
        {
            int row = _verticalCharactersPerRow <= 0 ? 0 : typedIndex / _verticalCharactersPerRow;
            float contentHeight = GetContentHeight(verticalContent, target);
            float viewportHeight = GetViewportHeight(verticalScrollRect);
            float maxOffset = Mathf.Max(0f, contentHeight - viewportHeight);
            float lineHeight = Mathf.Max(1f, target.fontSize * lineHeightMultiplier);
            float offset = row * lineHeight;
            verticalScrollRect.verticalNormalizedPosition = maxOffset <= 0f ? 1f : Mathf.Clamp01(1f - offset / maxOffset);
        }
    }

    private void UpdateContentSize()
    {
        if (_activeFlowDirection == ArticleTextFlowDirection.LeftToRight)
        {
            UpdateContentSize(horizontalContent, horizontalArticleText, true);
        }
        else
        {
            UpdateContentSize(verticalContent, verticalArticleText, false);
        }
    }

    private void UpdateContentSize(RectTransform content, TMP_Text text, bool horizontal)
    {
        if (content == null || text == null) return;

        RectTransform textRect = text.rectTransform;
        ScrollRect scrollRect = horizontal ? FindScrollRect(content, true) : FindScrollRect(content, false);
        float viewportWidth = GetViewportWidth(scrollRect);
        float viewportHeight = GetViewportHeight(scrollRect);
        Vector2 glyphSize = GetGlyphSize(text);
        float lineHeight = Mathf.Max(1f, glyphSize.y * lineHeightMultiplier);
        float horizontalMargins = text.margin.x + text.margin.z;
        float verticalMargins = text.margin.y + text.margin.w;
        int rawCharacterCount = string.IsNullOrEmpty(_approvedArticleText) ? 0 : _approvedArticleText.Length;
        int lineOrColumnCount = horizontal
            ? Mathf.CeilToInt((float)Mathf.Max(1, rawCharacterCount) / Mathf.Max(1, _horizontalRowsPerColumn))
            : Mathf.CeilToInt((float)Mathf.Max(1, rawCharacterCount) / Mathf.Max(1, _verticalCharactersPerRow));
        float preferredWidth = horizontal
            ? lineOrColumnCount * glyphSize.x + horizontalMargins
            : viewportWidth;
        float preferredHeight = horizontal
            ? _horizontalRowsPerColumn * lineHeight + verticalMargins
            : lineOrColumnCount * lineHeight + verticalMargins;
        float safeContentHeight = Mathf.Max(1f, preferredHeight + lineHeight);

        // ScrollView 的 Content 必须从 Viewport 左上角开始，而不是使用 Stretch + Pivot 0.5。
        // 否则给 sizeDelta.x/sizeDelta.y 赋值时，Unity 会把超出尺寸平均分配到两侧，
        // 产生 Pos X=1500、Left/Right=1500 等偏移，正文就会落到可视区域之外。
        SetTopLeftLayout(content);
        SetTopLeftLayout(textRect);

        // Content 必须容纳完整格式化文本；Viewport 只负责可视裁剪。
        // 横排时正文高度可能超过 Viewport，高度不能固定为 viewportHeight，
        // 否则底部行会被 Content 自身截掉，ScrollRect 也无法滚动到它们。
        float contentWidth = horizontal ? Mathf.Max(viewportWidth, preferredWidth) : viewportWidth;
        float contentHeight = Mathf.Max(viewportHeight, safeContentHeight);
        content.sizeDelta = new Vector2(contentWidth, contentHeight);
        textRect.sizeDelta = new Vector2(contentWidth, contentHeight);
        textRect.anchoredPosition = Vector2.zero;
    }

    private static void SetTopLeftLayout(RectTransform rect)
    {
        if (rect == null) return;
        rect.anchorMin = new Vector2(0f, 1f);
        rect.anchorMax = new Vector2(0f, 1f);
        rect.pivot = new Vector2(0f, 1f);
        rect.anchoredPosition = Vector2.zero;
    }

    private static ScrollRect FindScrollRect(RectTransform content, bool horizontal)
    {
        if (content == null) return null;
        Transform viewport = content.parent;
        if (viewport == null) return null;
        Transform scrollView = viewport.parent;
        return scrollView == null ? null : scrollView.GetComponent<ScrollRect>();
    }

    private void ScrollActiveRect(float amount)
    {
        if (_activeFlowDirection == ArticleTextFlowDirection.LeftToRight && horizontalScrollRect != null)
        {
            horizontalScrollRect.horizontalNormalizedPosition = Mathf.Clamp01(horizontalScrollRect.horizontalNormalizedPosition + amount);
        }
        else if (_activeFlowDirection == ArticleTextFlowDirection.TopToBottom && verticalScrollRect != null)
        {
            verticalScrollRect.verticalNormalizedPosition = Mathf.Clamp01(verticalScrollRect.verticalNormalizedPosition - amount);
        }
    }

    private void ResetScrollPositions()
    {
        if (horizontalScrollRect != null) horizontalScrollRect.horizontalNormalizedPosition = 0f;
        if (verticalScrollRect != null) verticalScrollRect.verticalNormalizedPosition = 1f;
    }

    private TMP_Text GetActiveText()
    {
        return _activeFlowDirection == ArticleTextFlowDirection.TopToBottom
            ? (verticalArticleText != null ? verticalArticleText : horizontalArticleText)
            : (horizontalArticleText != null ? horizontalArticleText : verticalArticleText);
    }

    private ThemeDefinition FindThemeDefinition(string themeId)
    {
        ThemeDefinition definition;
        return themeCatalog != null && themeCatalog.TryGetTheme(themeId, out definition) ? definition : null;
    }

    private int CalculateRowsPerColumn()
    {
        TMP_Text target = horizontalArticleText;
        if (target == null) return 1;

        float viewportHeight = GetViewportHeight(horizontalScrollRect);
        Vector2 glyphSize = GetGlyphSize(target);
        float verticalMargins = target.margin.y + target.margin.w;
        float availableHeight = Mathf.Max(1f, viewportHeight - verticalMargins);
        float lineHeight = Mathf.Max(1f, glyphSize.y * lineHeightMultiplier);
        return Mathf.Max(1, Mathf.FloorToInt(availableHeight / lineHeight));
    }

    private static void ForceViewportLayout(ScrollRect scrollRect)
    {
        if (scrollRect == null || scrollRect.viewport == null) return;
        LayoutRebuilder.ForceRebuildLayoutImmediate(scrollRect.viewport);
    }

    private int CalculateCharactersPerRow()
    {
        TMP_Text target = verticalArticleText;
        if (target == null) return 1;

        float viewportWidth = GetViewportWidth(verticalScrollRect);
        Vector2 glyphSize = GetGlyphSize(target);
        float horizontalMargins = target.margin.x + target.margin.z;
        float availableWidth = Mathf.Max(1f, viewportWidth - horizontalMargins);
        float characterWidth = Mathf.Max(1f, glyphSize.x);
        return Mathf.Max(1, Mathf.FloorToInt(availableWidth / characterWidth));
    }

    private static Vector2 GetGlyphSize(TMP_Text target)
    {
        if (target == null) return Vector2.one;
        Vector2 size = target.GetPreferredValues("国");
        return new Vector2(Mathf.Max(1f, size.x), Mathf.Max(1f, size.y));
    }

    private static string FormatHorizontalColumns(string text, int rowsPerColumn, int verifiedLength, Color verifiedColor)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        int rows = Mathf.Max(1, rowsPerColumn);
        int columns = Mathf.CeilToInt((float)text.Length / rows);
        StringBuilder builder = new StringBuilder(text.Length + rows * columns);
        string colorTag = ColorUtility.ToHtmlStringRGBA(verifiedColor);
        for (int row = 0; row < rows; row++)
        {
            for (int column = 0; column < columns; column++)
            {
                int index = column * rows + row;
                if (column > 0) builder.Append('\u3000');
                if (index < text.Length) AppendColoredCharacter(builder, text[index], index < verifiedLength, colorTag);
            }
            if (row < rows - 1) builder.Append('\n');
        }
        return builder.ToString();
    }

    private static string FormatVerticalRows(string text, int charactersPerRow, int verifiedLength, Color verifiedColor)
    {
        if (string.IsNullOrEmpty(text)) return string.Empty;
        int width = Mathf.Max(1, charactersPerRow);
        StringBuilder builder = new StringBuilder(text.Length + text.Length / width);
        string colorTag = ColorUtility.ToHtmlStringRGBA(verifiedColor);
        for (int i = 0; i < text.Length; i++)
        {
            if (i > 0 && i % width == 0) builder.Append('\n');
            AppendColoredCharacter(builder, text[i], i < verifiedLength, colorTag);
        }
        return builder.ToString();
    }

    private static void AppendColoredCharacter(StringBuilder builder, char character, bool verified, string colorTag)
    {
        if (verified) builder.Append("<color=#").Append(colorTag).Append('>');
        builder.Append(character);
        if (verified) builder.Append("</color>");
    }

    private static void ForceLayoutUpdate(TMP_Text target)
    {
        if (target == null) return;
        Canvas.ForceUpdateCanvases();
        target.ForceMeshUpdate();
    }

    private static float GetViewportWidth(ScrollRect scrollRect)
    {
        if (scrollRect == null) return 1f;
        RectTransform viewport = scrollRect.viewport != null ? scrollRect.viewport : scrollRect.GetComponent<RectTransform>();
        if (viewport == null) return 1f;
        float width = viewport.rect.width;
        if (width <= 1f) width = Mathf.Abs(viewport.sizeDelta.x);
        if (width <= 1f) width = Mathf.Abs(scrollRect.GetComponent<RectTransform>().rect.width);
        return Mathf.Max(1f, width);
    }

    private static float GetViewportHeight(ScrollRect scrollRect)
    {
        if (scrollRect == null) return 1f;
        RectTransform viewport = scrollRect.viewport != null ? scrollRect.viewport : scrollRect.GetComponent<RectTransform>();
        if (viewport == null) return 1f;
        float height = viewport.rect.height;
        if (height <= 1f) height = Mathf.Abs(viewport.sizeDelta.y);
        if (height <= 1f) height = Mathf.Abs(scrollRect.GetComponent<RectTransform>().rect.height);
        return Mathf.Max(1f, height);
    }

    private static float GetContentWidth(RectTransform content, TMP_Text target)
    {
        return content == null ? (target == null ? 1f : target.preferredWidth) : Mathf.Max(1f, content.rect.width);
    }

    private static float GetContentHeight(RectTransform content, TMP_Text target)
    {
        return content == null ? (target == null ? 1f : target.preferredHeight) : Mathf.Max(1f, content.rect.height);
    }

    private string BuildApprovedText(IList<JudgeCharacterResult> characterResults)
    {
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < characterResults.Count; i++)
        {
            JudgeCharacterResult result = characterResults[i];
            if (result == null || (result.verdict != JudgeVerdict.PASS && result.verdict != JudgeVerdict.FUZZY_PASS)) continue;

            ArticleContentUnit unit;
            if (_currentArticleData != null && _currentArticleData.TryGetUnitByArticleIndex(result.articleIndex, out unit) && unit != null && !string.IsNullOrEmpty(unit.text))
            {
                builder.Append(unit.text);
            }
            else if (!string.IsNullOrEmpty(result.targetText))
            {
                builder.Append(result.targetText);
            }
        }
        return builder.ToString();
    }

    private void ResetArticleDisplay()
    {
        _currentArticleData = null;
        _currentArticleId = string.Empty;
        _loadedOriginalText = string.Empty;
        _approvedArticleText = string.Empty;
        _verifiedArticleCharacterCount = 0;
        _processedBatchIds.Clear();
        ResetScrollPositions();
        RenderApprovedArticleText(true);
    }

    private void SubscribeToArticleStyleManager()
    {
        ArticleStyleManager manager = articleStyleManager;
        if (manager == _subscribedArticleStyleManager) return;
        UnsubscribeFromArticleStyleManager();
        _subscribedArticleStyleManager = manager;
        if (_subscribedArticleStyleManager != null)
        {
            _subscribedArticleStyleManager.StyleChanged += HandleArticleStyleChanged;
            if (_subscribedArticleStyleManager.CurrentStyle != null)
            {
                ApplyArticleStyle(_subscribedArticleStyleManager.CurrentStyle);
            }
        }
    }

    private void UnsubscribeFromArticleStyleManager()
    {
        if (_subscribedArticleStyleManager != null)
        {
            _subscribedArticleStyleManager.StyleChanged -= HandleArticleStyleChanged;
        }
        _subscribedArticleStyleManager = null;
    }

    private void HandleArticleStyleChanged(ArticleStyleSnapshot style)
    {
        ApplyArticleStyle(style);
        if (_currentArticleData != null && style != null &&
            string.Equals(style.articleId, _currentArticleId, StringComparison.Ordinal))
        {
            RenderApprovedArticleText(false);
        }
    }

    /// <summary>
    /// 接收文章样式管理器生成的运行时快照。第一阶段未配置 layoutAsset 时继续使用旧排版回退。
    /// </summary>
    public void ApplyArticleStyle(ArticleStyleSnapshot style)
    {
        _currentArticleStyle = style;
        if (style == null) return;
        SetActiveFlowDirection(style.flowDirection);
        _typingDisplayColor = style.normalTextColor;
        _typingDisplayVerifiedColor = style.verifiedTextColor;
        ApplyTextStyle(horizontalArticleText, style);
        ApplyTextStyle(verticalArticleText, style);
    }

    private static void ApplyTextStyle(TMP_Text target, ArticleStyleSnapshot style)
    {
        if (target == null || style == null) return;
        if (style.font != null) target.font = style.font;
        target.fontSize = Mathf.Max(1, style.fontSize);
        target.color = style.normalTextColor;
        target.alignment = style.alignment;
        target.lineSpacing = Mathf.Max(0.1f, style.lineSpacing);
    }

    private void SubscribeToSession()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (session == _subscribedSession) return;
        UnsubscribeFromSession();
        _subscribedSession = session;
        if (_subscribedSession != null) _subscribedSession.ThemeIdChanged += HandleThemeIdChanged;
    }

    private void UnsubscribeFromSession()
    {
        if (_subscribedSession != null) _subscribedSession.ThemeIdChanged -= HandleThemeIdChanged;
        _subscribedSession = null;
    }

    private void SubscribeToInput()
    {
        if (keyboardInputHandler == _subscribedInput) return;
        UnsubscribeFromInput();
        _subscribedInput = keyboardInputHandler;
        if (_subscribedInput != null) _subscribedInput.InputActivity += HandleInputActivity;
    }

    private void UnsubscribeFromInput()
    {
        if (_subscribedInput != null) _subscribedInput.InputActivity -= HandleInputActivity;
        _subscribedInput = null;
    }

    private void SubscribeToGameplayController()
    {
        if (gameplayController == _subscribedGameplayController) return;
        UnsubscribeFromGameplayController();
        _subscribedGameplayController = gameplayController;
        if (_subscribedGameplayController != null)
        {
            _subscribedGameplayController.ArticleScrollUpRequested += ScrollArticleUp;
            _subscribedGameplayController.ArticleScrollDownRequested += ScrollArticleDown;
        }
    }

    private void UnsubscribeFromGameplayController()
    {
        if (_subscribedGameplayController != null)
        {
            _subscribedGameplayController.ArticleScrollUpRequested -= ScrollArticleUp;
            _subscribedGameplayController.ArticleScrollDownRequested -= ScrollArticleDown;
        }
        _subscribedGameplayController = null;
    }

    private void HandleInputActivity()
    {
        ReturnToTypingPosition();
    }

    private void HandleThemeIdChanged(string themeId)
    {
        ApplyDisplayThemeById(themeId);
        if (articleStyleManager != null && articleStyleManager.CurrentStyle != null)
        {
            ApplyArticleStyle(articleStyleManager.CurrentStyle);
        }
    }

    private void NotifyArticleLoadFailed(string articleId)
    {
        if (ArticleLoadFailed != null) ArticleLoadFailed(articleId);
    }
}
