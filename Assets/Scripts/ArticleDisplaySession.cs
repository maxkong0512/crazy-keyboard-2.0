using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    [SerializeField] private ArticleStyleManager articleStyleManager;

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

    [Header("SentencePreview 显现动画")]
    [SerializeField, Min(0f)] private float sentencePreviewRevealDuration = 0.18f;
    [SerializeField, Min(0f)] private float sentencePreviewRevealInterval = 0.04f;
    [SerializeField, Min(0f)] private float sentencePreviewRevealDistance = 24f;
    [SerializeField] private bool sentencePreviewRevealUseFade = true;

    [Header("输入与统一控制")]
    [SerializeField] private KeyboardInputHandler keyboardInputHandler;
    [SerializeField] private GameplayController gameplayController;

    private readonly HashSet<string> _processedBatchIds = new HashSet<string>();
    private readonly Dictionary<int, TextMeshProUGUI> _runtimeCharacterViews = new Dictionary<int, TextMeshProUGUI>();
    private readonly HashSet<int> _pendingVerifiedAnimationIndexes = new HashSet<int>();
    private readonly HashSet<int> _sentencePreviewAnimatedIndexes = new HashSet<int>();
    private Coroutine _sentencePreviewRevealCoroutine;
    private string _sentencePreviewSnapshot = string.Empty;
    public event Action<int, TextMeshProUGUI> CharacterBecameVerified;
    public event Action LayoutWillRebuild;
    private GameSessionContext _subscribedSession;
    private KeyboardInputHandler _subscribedInput;
    private GameplayController _subscribedGameplayController;
    private ArticleStyleManager _subscribedArticleStyleManager;
    private ArticleStyleSnapshot _currentArticleStyle;
    private ArticleData _currentArticleData;
    private string _currentArticleId = string.Empty;
    private string _loadedOriginalText = string.Empty;
    private string _approvedArticleText = string.Empty;
    private string _displayedArticleText = string.Empty;
    private int _displayedArticleCharacterCount;
    private int _verifiedArticleCharacterCount;
    private Color _typingDisplayColor = Color.white;
    private Color _typingDisplayVerifiedColor = Color.green;
    private ArticleTextFlowDirection _activeFlowDirection = ArticleTextFlowDirection.LeftToRight;
    private float _runtimeLayoutScale = 1f;
    private int _horizontalRowsPerColumn = 1;
    private int _verticalCharactersPerRow = 1;

    public string CurrentArticleId { get { return _currentArticleId; } }
    public string LoadedOriginalText { get { return _loadedOriginalText; } }
    public string ApprovedArticleText { get { return _approvedArticleText; } }
    public ArticleTextFlowDirection ActiveFlowDirection { get { return _activeFlowDirection; } }
    public Color VerifiedTextColor { get { return _currentArticleStyle == null ? _typingDisplayVerifiedColor : _currentArticleStyle.verifiedTextColor; } }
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
    public event Action<string> PassedTextChanged;

    private void OnEnable()
    {
        SubscribeToSession();
        SubscribeToInput();
        SubscribeToGameplayController();
        SubscribeToArticleStyleManager();
    }

    private void Start()
    {
        // 若 PracticeController 已先加载文章，不能再次初始化并清空首句预览。
        if (_currentArticleData == null)
        {
            ReloadFromCurrentSession();
        }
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
        if (articleStyleManager == null)
        {
            Debug.LogError("ArticleDisplaySession 未绑定 ArticleStyleManager，无法加载文章固定样式。", this);
        }
        else
        {
            GameSessionContext session = GameSessionContext.Instance;
            bool hasCurrentArticle = session != null && session.CurrentSession != null &&
                session.CurrentSession.articleIds != null &&
                session.CurrentSession.currentArticleIndex >= 0 &&
                session.CurrentSession.currentArticleIndex < session.CurrentSession.articleIds.Count;

            if (hasCurrentArticle)
            {
                bool styleLoaded = articleStyleManager.ApplyStyleForCurrentArticle();
                if (!styleLoaded)
                {
                    Debug.LogWarning("ArticleDisplaySession 未能加载当前文章的 ArticleStyleCatalog 样式。", this);
                }
                else if (articleStyleManager.CurrentStyle != null)
                {
                    // 不依赖 StyleChanged 事件的触发时序，首次加载时强制同步完整快照。
                    ApplyArticleStyle(articleStyleManager.CurrentStyle);
                }
            }
        }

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
        _loadedOriginalText = articleData.OriginalText ?? string.Empty;
        _approvedArticleText = string.Empty;
        _displayedArticleText = string.Empty;
        _displayedArticleCharacterCount = 0;
        _verifiedArticleCharacterCount = 0;
        _processedBatchIds.Clear();
        StopSentencePreviewRevealAnimation();
        _sentencePreviewAnimatedIndexes.Clear();
        _sentencePreviewSnapshot = string.Empty;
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
        int lastVerifiedArticleIndex = -1;
        for (int i = 0; i < batchResult.characterResults.Count; i++)
        {
            JudgeCharacterResult result = batchResult.characterResults[i];
            if (result != null &&
                (result.verdict == JudgeVerdict.PASS || result.verdict == JudgeVerdict.FUZZY_PASS))
            {
                lastVerifiedArticleIndex = Mathf.Max(lastVerifiedArticleIndex, result.articleIndex);
            }
        }

        _verifiedArticleCharacterCount = Mathf.Max(
            _verifiedArticleCharacterCount,
            lastVerifiedArticleIndex + 1);
        _displayedArticleCharacterCount = _verifiedArticleCharacterCount;
        for (int i = 0; i < batchResult.characterResults.Count; i++)
        {
            JudgeCharacterResult result = batchResult.characterResults[i];
            if (result != null &&
                (result.verdict == JudgeVerdict.PASS || result.verdict == JudgeVerdict.FUZZY_PASS))
            {
                _pendingVerifiedAnimationIndexes.Add(result.articleIndex);
            }
        }
        RenderApprovedArticleText(true);
        for (int i = 0; i < batchResult.characterResults.Count; i++)
        {
            JudgeCharacterResult result = batchResult.characterResults[i];
            if (result == null ||
                (result.verdict != JudgeVerdict.PASS && result.verdict != JudgeVerdict.FUZZY_PASS)) continue;
            TextMeshProUGUI characterView;
            if (_runtimeCharacterViews.TryGetValue(result.articleIndex, out characterView) && CharacterBecameVerified != null)
            {
                CharacterBecameVerified.Invoke(result.articleIndex, characterView);
                _pendingVerifiedAnimationIndexes.Remove(result.articleIndex);
            }
        }
    }

    public void ClearPassedText()
    {
        if (_approvedArticleText.Length == 0 && string.IsNullOrEmpty(PassedText)) return;
        _approvedArticleText = string.Empty;
        _displayedArticleText = string.Empty;
        _displayedArticleCharacterCount = 0;
        _verifiedArticleCharacterCount = 0;
        StopSentencePreviewRevealAnimation();
        _sentencePreviewAnimatedIndexes.Clear();
        _sentencePreviewSnapshot = string.Empty;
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
        _displayedArticleText = text ?? string.Empty;
        bool previewContinues = !string.IsNullOrEmpty(_sentencePreviewSnapshot) &&
            _displayedArticleText.StartsWith(_sentencePreviewSnapshot, StringComparison.Ordinal);
        if (!previewContinues)
        {
            _sentencePreviewAnimatedIndexes.Clear();
        }
        _sentencePreviewSnapshot = _displayedArticleText;
        _displayedArticleCharacterCount = _displayedArticleText.Length;
        _verifiedArticleCharacterCount = Mathf.Clamp(verifiedCharacterCount, 0, _loadedOriginalText.Length);
        if (resetScroll)
        {
            ResetScrollPositions();
        }

        RenderApprovedArticleText(true);
        StartSentencePreviewRevealAnimation();
    }

    /// <summary>
    /// 输入活动时不再使用旧的动态排版滚动算法。
    /// 固定布局的 ScrollRect 位置只由用户手动滚动，或由固定布局专用流程更新。
    /// </summary>
    public void ReturnToTypingPosition()
    {
        // ArticleLayoutAsset 使用固定坐标；旧的“按已验证字符数推算滚动位置”
        // 与固定布局坐标系不兼容，因此输入活动时保持当前滚动位置不变。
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

    private void SetActiveFlowDirection(ArticleTextFlowDirection direction)
    {
        _activeFlowDirection = direction;
        bool vertical = direction == ArticleTextFlowDirection.TopToBottom;
        Debug.Log("ArticleDisplaySession：activeFlow=" + direction +
                  ", activeView=" + (vertical ? "Vertical" : "Horizontal"), this);
        if (horizontalLayoutRoot != null) horizontalLayoutRoot.SetActive(!vertical);
        if (verticalLayoutRoot != null) verticalLayoutRoot.SetActive(vertical);
        if (horizontalArticleText != null) horizontalArticleText.gameObject.SetActive(!vertical);
        if (verticalArticleText != null) verticalArticleText.gameObject.SetActive(vertical);
        if (horizontalScrollRect != null) horizontalScrollRect.gameObject.SetActive(!vertical);
        if (verticalScrollRect != null) verticalScrollRect.gameObject.SetActive(vertical);
    }

    private void RenderApprovedArticleText(bool notify)
    {
        TMP_Text target = GetActiveText();
        if (target == null) return;

        Canvas.ForceUpdateCanvases();
        if (_currentArticleStyle == null || _currentArticleStyle.layoutAsset == null)
        {
            target.text = string.Empty;
            Debug.LogError("当前文章没有 ArticleLayoutAsset 固定排版，已停止正文渲染。请先在 Article Layout Builder 中生成并保存布局。", this);
            if (notify && PassedTextChanged != null) PassedTextChanged(string.Empty);
            return;
        }

        UpdateFixedContentSize();
        RenderFixedLayout(target);
        ForceLayoutUpdate(target);
        if (notify && PassedTextChanged != null) PassedTextChanged(target.text ?? string.Empty);
    }

    private void RenderFixedLayout(TMP_Text target)
    {
        ArticleLayoutAsset layout = _currentArticleStyle.layoutAsset;
        if (target != null)
        {
            target.text = string.Empty;
            target.enabled = false;
        }

        RectTransform content = _activeFlowDirection == ArticleTextFlowDirection.TopToBottom ? verticalContent : horizontalContent;
        if (content == null || layout == null) return;

        if (LayoutWillRebuild != null) LayoutWillRebuild.Invoke();
        ClearRuntimeCharacterViews(content);
        _runtimeCharacterViews.Clear();
        string original = _loadedOriginalText ?? string.Empty;
        for (int i = 0; i < layout.characters.Count; i++)
        {
            ArticleLayoutCharacter item = layout.characters[i];
            if (item == null || item.articleIndex < 0 || item.articleIndex >= original.Length) continue;

            GameObject characterObject = new GameObject("ArticleCharacter_" + item.articleIndex);
            characterObject.transform.SetParent(content, false);
            TextMeshProUGUI characterView = characterObject.AddComponent<TextMeshProUGUI>();
            RectTransform characterRect = characterView.rectTransform;
            SetTopLeftLayout(characterRect);
            characterRect.anchoredPosition = item.position * _runtimeLayoutScale;
            characterRect.sizeDelta = item.size * _runtimeLayoutScale;
            characterView.text = original[item.articleIndex].ToString();
            characterView.font = _currentArticleStyle.font != null
                ? _currentArticleStyle.font
                : (target != null ? target.font : null);
            characterView.fontSize = Mathf.Max(1f, _currentArticleStyle.fontSize * _runtimeLayoutScale);
            characterView.alignment = _currentArticleStyle.alignment;
            characterView.textWrappingMode = TextWrappingModes.NoWrap;
            characterView.overflowMode = TextOverflowModes.Overflow;
            characterView.richText = false;
            characterView.raycastTarget = false;
            bool visible = item.articleIndex < _displayedArticleCharacterCount;
            bool verified = item.articleIndex < _verifiedArticleCharacterCount;
            bool pendingAnimation = _pendingVerifiedAnimationIndexes.Contains(item.articleIndex);
            bool pendingSentencePreviewAnimation = visible && !verified &&
                !_sentencePreviewAnimatedIndexes.Contains(item.articleIndex);
            Color displayColor = verified ? _currentArticleStyle.verifiedTextColor : _currentArticleStyle.normalTextColor;
            if (pendingAnimation)
            {
                displayColor.a = 0f;
            }
            characterView.color = displayColor;
            characterObject.SetActive(visible && !pendingSentencePreviewAnimation);
            _runtimeCharacterViews[item.articleIndex] = characterView;
        }
    }

    private void StartSentencePreviewRevealAnimation()
    {
        StopSentencePreviewRevealAnimation();
        List<TextMeshProUGUI> revealViews = new List<TextMeshProUGUI>();
        foreach (KeyValuePair<int, TextMeshProUGUI> pair in _runtimeCharacterViews)
        {
            if (pair.Key < _verifiedArticleCharacterCount || _sentencePreviewAnimatedIndexes.Contains(pair.Key)) continue;
            if (pair.Key >= _displayedArticleCharacterCount || pair.Value == null) continue;
            revealViews.Add(pair.Value);
        }

        revealViews.Sort(CompareSentencePreviewViews);
        if (revealViews.Count > 0)
        {
            _sentencePreviewRevealCoroutine = StartCoroutine(RevealSentencePreviewCharacters(revealViews));
        }
    }

    private int CompareSentencePreviewViews(TextMeshProUGUI left, TextMeshProUGUI right)
    {
        if (left == null || right == null) return 0;
        int leftIndex = GetArticleIndexFromCharacterView(left);
        int rightIndex = GetArticleIndexFromCharacterView(right);
        ArticleLayoutAsset layout = _currentArticleStyle == null ? null : _currentArticleStyle.layoutAsset;
        ArticleLayoutCharacter leftItem;
        ArticleLayoutCharacter rightItem;
        if (layout == null || !layout.TryGetCharacter(leftIndex, out leftItem) ||
            !layout.TryGetCharacter(rightIndex, out rightItem))
        {
            return leftIndex.CompareTo(rightIndex);
        }

        if (_activeFlowDirection == ArticleTextFlowDirection.TopToBottom)
        {
            int rowCompare = rightItem.position.y.CompareTo(leftItem.position.y);
            if (rowCompare != 0) return rowCompare;
            return leftItem.position.x.CompareTo(rightItem.position.x);
        }

        bool rightToLeft = _activeFlowDirection == ArticleTextFlowDirection.RightToLeft;
        int columnCompare = rightToLeft
            ? rightItem.position.x.CompareTo(leftItem.position.x)
            : leftItem.position.x.CompareTo(rightItem.position.x);
        if (columnCompare != 0) return columnCompare;
        return rightItem.position.y.CompareTo(leftItem.position.y);
    }

    private static int GetArticleIndexFromCharacterView(TextMeshProUGUI characterView)
    {
        if (characterView == null || characterView.gameObject == null) return int.MaxValue;
        const string prefix = "ArticleCharacter_";
        string objectName = characterView.gameObject.name;
        if (!objectName.StartsWith(prefix, StringComparison.Ordinal)) return int.MaxValue;
        int articleIndex;
        return int.TryParse(objectName.Substring(prefix.Length), out articleIndex) ? articleIndex : int.MaxValue;
    }

    private IEnumerator RevealSentencePreviewCharacters(List<TextMeshProUGUI> revealViews)
    {
        for (int i = 0; i < revealViews.Count; i++)
        {
            TextMeshProUGUI characterView = revealViews[i];
            if (characterView == null) continue;
            int articleIndex = GetArticleIndexFromCharacterView(characterView);
            RectTransform rect = characterView.rectTransform;
            Vector2 finalPosition = rect.anchoredPosition;
            Vector2 direction = _activeFlowDirection == ArticleTextFlowDirection.TopToBottom
                ? Vector2.left
                : Vector2.up;
            rect.anchoredPosition = finalPosition + direction * sentencePreviewRevealDistance;
            Color finalColor = characterView.color;
            Color startColor = finalColor;
            if (sentencePreviewRevealUseFade) startColor.a = 0f;
            characterView.color = startColor;
            characterView.gameObject.SetActive(true);

            float elapsed = 0f;
            while (elapsed < sentencePreviewRevealDuration)
            {
                if (characterView == null) yield break;
                elapsed += Time.unscaledDeltaTime;
                float t = sentencePreviewRevealDuration <= 0f ? 1f : Mathf.Clamp01(elapsed / sentencePreviewRevealDuration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                rect.anchoredPosition = Vector2.Lerp(finalPosition + direction * sentencePreviewRevealDistance, finalPosition, eased);
                characterView.color = Color.Lerp(startColor, finalColor, eased);
                yield return null;
            }

            if (characterView != null)
            {
                rect.anchoredPosition = finalPosition;
                characterView.color = finalColor;
                _sentencePreviewAnimatedIndexes.Add(articleIndex);
            }

            if (sentencePreviewRevealInterval > 0f)
            {
                yield return new WaitForSecondsRealtime(sentencePreviewRevealInterval);
            }
        }

        _sentencePreviewRevealCoroutine = null;
    }

    private void StopSentencePreviewRevealAnimation()
    {
        if (_sentencePreviewRevealCoroutine != null)
        {
            StopCoroutine(_sentencePreviewRevealCoroutine);
            _sentencePreviewRevealCoroutine = null;
        }
    }

    private void ClearRuntimeCharacterViews(RectTransform content)
    {
        if (content == null) return;
        for (int i = content.childCount - 1; i >= 0; i--)
        {
            Transform child = content.GetChild(i);
            if (child != null && child.name.StartsWith("ArticleCharacter_", StringComparison.Ordinal))
            {
                if (Application.isPlaying) Destroy(child.gameObject);
                else DestroyImmediate(child.gameObject);
            }
        }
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

        ScrollRect activeScrollRect = _activeFlowDirection == ArticleTextFlowDirection.TopToBottom
            ? verticalScrollRect
            : horizontalScrollRect;
        float viewportWidth = GetViewportWidth(activeScrollRect);
        float viewportHeight = GetViewportHeight(activeScrollRect);
        _runtimeLayoutScale = _activeFlowDirection == ArticleTextFlowDirection.TopToBottom
            ? viewportWidth / Mathf.Max(1f, layout.baseWidth)
            : viewportHeight / Mathf.Max(1f, layout.baseHeight);
        _runtimeLayoutScale = Mathf.Max(0.01f, _runtimeLayoutScale);

        float scaledWidth = layout.baseWidth * _runtimeLayoutScale;
        float scaledHeight = layout.baseHeight * _runtimeLayoutScale;
        float scaledMargin = Mathf.Max(0f, _currentArticleStyle.safeMargin) * _runtimeLayoutScale;
        content.sizeDelta = new Vector2(
            Mathf.Max(viewportWidth, scaledWidth + scaledMargin * 2f),
            Mathf.Max(viewportHeight, scaledHeight + scaledMargin * 2f));
        text.rectTransform.sizeDelta = new Vector2(layout.baseWidth, layout.baseHeight);
        text.rectTransform.localScale = Vector3.one;
        text.rectTransform.anchoredPosition = Vector2.zero;
    }

    private static string FormatFixedLayout(string text, ArticleLayoutAsset layout, int displayedLength, int verifiedLength, Color verifiedColor)
    {
        if (layout == null || string.IsNullOrEmpty(text)) return string.Empty;

        bool hasExplicitGrid = false;
        for (int i = 0; i < layout.characters.Count; i++)
        {
            ArticleLayoutCharacter item = layout.characters[i];
            if (item != null && (item.lineIndex != 0 || item.slotIndex != 0 || item.forceBreakAfter))
            {
                hasExplicitGrid = true;
                break;
            }
        }

        // 固定布局必须来自新版显式网格数据；不再使用旧坐标推导回退。
        if (!hasExplicitGrid)
        {
            Debug.LogError("ArticleLayoutAsset 缺少显式 lineIndex/slotIndex 数据，无法使用固定排版。", layout);
            return string.Empty;
        }

        int maxLine = 0;
        int maxSlot = 0;
        Dictionary<int, ArticleLayoutCharacter> byGrid = new Dictionary<int, ArticleLayoutCharacter>();
        for (int i = 0; i < layout.characters.Count; i++)
        {
            ArticleLayoutCharacter item = layout.characters[i];
            if (item == null || item.articleIndex < 0 || item.articleIndex >= text.Length) continue;
            int line = Mathf.Max(0, item.lineIndex);
            int slot = Mathf.Max(0, item.slotIndex);
            maxLine = Mathf.Max(maxLine, line);
            maxSlot = Mathf.Max(maxSlot, slot);
            int key = line * 100000 + slot;
            if (!byGrid.ContainsKey(key)) byGrid.Add(key, item);
        }

        string colorTag = ColorUtility.ToHtmlStringRGBA(verifiedColor);
        StringBuilder result = new StringBuilder();

        // TopToBottom 的横向位置不能用全角空格模拟：TMP 的空格宽度与 Builder
        // 保存的 cellWidth 不一定相同，误差会在右侧累积。使用 Layout 的 position.x
        // 作为每个字符的绝对横坐标，逐行换行保持 position.y 对应的视觉行。
        bool useAbsoluteHorizontalPosition = layout.flowDirection == ArticleTextFlowDirection.TopToBottom;
        for (int line = 0; line <= maxLine; line++)
        {
            if (line > 0) result.Append('\n');
            for (int slot = 0; slot <= maxSlot; slot++)
            {
                ArticleLayoutCharacter match;
                if (byGrid.TryGetValue(line * 100000 + slot, out match))
                {
                    if (useAbsoluteHorizontalPosition)
                    {
                        result.Append("<pos=");
                        result.Append(match.position.x.ToString("0.###", CultureInfo.InvariantCulture));
                        result.Append("px>");
                    }
                    else if (slot > 0)
                    {
                        result.Append('\u3000');
                    }

                    if (match.articleIndex < text.Length && match.articleIndex < displayedLength)
                    {
                        AppendColoredCharacter(result, text[match.articleIndex], match.articleIndex < verifiedLength, colorTag);
                    }
                    else if (!useAbsoluteHorizontalPosition)
                    {
                        result.Append('\u3000');
                    }
                }
                else if (!useAbsoluteHorizontalPosition)
                {
                    result.Append('\u3000');
                }
            }
        }

        return result.ToString();
    }

    private static string FormatLegacyFixedLayout(string text, ArticleLayoutAsset layout, int verifiedLength, Color verifiedColor)
    {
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
                if (match != null) AppendColoredCharacter(rows[row], text[match.articleIndex], match.articleIndex < verifiedLength, colorTag);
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
    }

    private void ReturnToTypingPositionAfterLayout()
    {
        // 固定 Layout 模式不使用旧的字符数量滚动推算。
        // ScrollRect 位置由用户手动滚动，避免旧动态布局坐标覆盖固定布局。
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
        _displayedArticleText = string.Empty;
        _displayedArticleCharacterCount = 0;
        _verifiedArticleCharacterCount = 0;
        _processedBatchIds.Clear();
        StopSentencePreviewRevealAnimation();
        _sentencePreviewAnimatedIndexes.Clear();
        _sentencePreviewSnapshot = string.Empty;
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
    /// 接收文章样式管理器生成的运行时快照。正文只使用快照中的固定布局资产。
    /// </summary>
    public void ApplyArticleStyle(ArticleStyleSnapshot style)
    {
        _currentArticleStyle = style;
        if (style == null) return;

        // 固定排版资产是运行时方向和视图选择的最终权威来源。
        ArticleTextFlowDirection effectiveDirection = style.flowDirection;
        if (style.layoutAsset != null)
        {
            effectiveDirection = style.layoutAsset.flowDirection;
            if (style.flowDirection != effectiveDirection)
            {
                Debug.LogWarning(
                    "ArticleDisplaySession：Catalog 流向与 Layout Asset 流向不一致，已优先使用 Layout Asset。" +
                    " articleId=" + style.articleId +
                    ", catalogFlow=" + style.flowDirection +
                    ", layoutFlow=" + effectiveDirection,
                    this);
            }
        }

        SetActiveFlowDirection(effectiveDirection);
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
        if (_subscribedSession != null) _subscribedSession.SessionChanged += HandleSessionChanged;
    }

    private void UnsubscribeFromSession()
    {
        if (_subscribedSession != null) _subscribedSession.SessionChanged -= HandleSessionChanged;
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

    private void HandleSessionChanged()
    {
        if (articleStyleManager == null)
        {
            Debug.LogError("ArticleDisplaySession 未绑定 ArticleStyleManager，无法响应当前文章样式变化。", this);
            return;
        }

        articleStyleManager.ApplyStyleForCurrentArticle();
        if (articleStyleManager.CurrentStyle != null)
        {
            ApplyArticleStyle(articleStyleManager.CurrentStyle);
        }

        LoadCurrentArticleFromSession();
    }

    private void NotifyArticleLoadFailed(string articleId)
    {
        if (ArticleLoadFailed != null) ArticleLoadFailed(articleId);
    }
}
