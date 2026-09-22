using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class SentenceFocusCurrentSentenceController : MonoBehaviour
{
    [SerializeField] private SentenceFocusArticleLoader articleLoader;
    [SerializeField] private RectTransform sentenceContainer;
    [Tooltip("运行时自动创建的传送带文字内容层。Sentence 本身保留为固定背景。")]
    [SerializeField] private RectTransform conveyorTextContent;
    [SerializeField] private SentenceFocusCurrentSentenceStyleAsset currentSentenceStyle;
    [SerializeField] private int sentenceIndex;
    [SerializeField] private bool buildOnStart = true;

    [Header("当前句入场动画")]
    [SerializeField] private bool playEnterAnimation = true;
    [SerializeField, Min(0f)] private float enterOffsetY = 60f;
    [SerializeField, Min(0f)] private float enterDuration = 0.35f;
    [SerializeField, Min(0f)] private float enterStagger = 0.02f;
    [SerializeField, Range(0.1f, 1f)] private float enterInitialScale = 0.85f;

    private Coroutine _enterCoroutine;
    private readonly List<SentenceFocusContentUnit> _typeableUnits = new List<SentenceFocusContentUnit>();
    private readonly Dictionary<int, RectTransform> _characters = new Dictionary<int, RectTransform>();

    public event Action<int> SentenceLoaded;
    public SentenceFocusArticleData ArticleData { get; private set; }
    public int SentenceIndex => sentenceIndex;
    public bool IsEnterAnimationPlaying => _enterCoroutine != null;
    public IReadOnlyList<SentenceFocusContentUnit> TypeableUnits => _typeableUnits;
    public RectTransform SentenceContainer => sentenceContainer;
    public RectTransform ConveyorTextContent => EnsureConveyorTextContent();

    private void OnEnable()
    {
        if (articleLoader != null)
        {
            articleLoader.ArticleLoaded += HandleArticleLoaded;
        }
    }

    private void OnDisable()
    {
        if (articleLoader != null)
        {
            articleLoader.ArticleLoaded -= HandleArticleLoaded;
        }
    }

    private void Start()
    {
        if (buildOnStart && articleLoader != null && articleLoader.ArticleData != null)
        {
            LoadSentence(articleLoader.ArticleData, sentenceIndex);
        }
    }

    private void HandleArticleLoaded(SentenceFocusArticleData article, SentenceFocusLayoutAsset layout)
    {
        LoadSentence(article, sentenceIndex);
    }

    public void LoadSentence(SentenceFocusArticleData article, int requestedSentenceIndex)
    {
        ArticleData = article;
        sentenceIndex = requestedSentenceIndex;
        ClearCharacters();
        _typeableUnits.Clear();

        if (article == null || !article.TryGetSentence(sentenceIndex, out SentenceFocusSentenceRange sentence))
        {
            Debug.LogWarning("SentenceFocusCurrentSentenceController：找不到句子索引 " + sentenceIndex, this);
            return;
        }

        if (sentenceContainer == null)
        {
            Debug.LogWarning("SentenceFocusCurrentSentenceController：没有设置 Sentence Container。", this);
            return;
        }

        SentenceFocusCurrentSentenceStyleAsset style = currentSentenceStyle;
        if (style == null)
        {
            Debug.LogWarning("SentenceFocusCurrentSentenceController：没有设置当前句样式。", this);
            return;
        }
        if (style.Font == null)
        {
            Debug.LogError("SentenceFocusCurrentSentenceController：当前句样式没有设置中文 TMP Font Asset。", this);
            return;
        }

        List<RectTransform> orderedCharacters = new List<RectTransform>();

        for (int i = 0; i < article.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = article.ContentUnits[i];
            if (unit == null || unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex)
            {
                continue;
            }

            RectTransform character = CreateCharacter(unit, style);
            _characters[unit.articleIndex] = character;
            orderedCharacters.Add(character);
            if (unit.isTypeable)
            {
                _typeableUnits.Add(unit);
            }
        }

        ArrangeCharacters(orderedCharacters, style);
        SyncCharacterColliders(orderedCharacters);
        Physics2D.SyncTransforms();
        if (_enterCoroutine != null)
        {
            StopCoroutine(_enterCoroutine);
            _enterCoroutine = null;
        }

        if (playEnterAnimation && orderedCharacters.Count > 0)
        {
            _enterCoroutine = StartCoroutine(PlayEnterAnimation(orderedCharacters));
        }

        SentenceLoaded?.Invoke(sentenceIndex);
    }

    public bool TryGetCharacter(int articleIndex, out RectTransform character)
    {
        return _characters.TryGetValue(articleIndex, out character) && character != null;
    }

    private IEnumerator PlayEnterAnimation(List<RectTransform> characters)
    {
        List<Vector2> targetPositions = new List<Vector2>(characters.Count);
        List<Vector3> targetScales = new List<Vector3>(characters.Count);
        List<CanvasGroup> canvasGroups = new List<CanvasGroup>(characters.Count);

        for (int i = 0; i < characters.Count; i++)
        {
            RectTransform character = characters[i];
            if (character == null)
            {
                targetPositions.Add(Vector2.zero);
                targetScales.Add(Vector3.one);
                canvasGroups.Add(null);
                continue;
            }

            targetPositions.Add(character.anchoredPosition);
            targetScales.Add(character.localScale);
            CanvasGroup group = character.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = character.gameObject.AddComponent<CanvasGroup>();
            }

            canvasGroups.Add(group);
            character.anchoredPosition += Vector2.down * enterOffsetY;
            character.localScale = targetScales[i] * enterInitialScale;
            group.alpha = 0f;
        }

        float elapsed = 0f;
        float totalDuration = enterDuration + Mathf.Max(0f, enterStagger) * Mathf.Max(0, characters.Count - 1);
        while (elapsed < totalDuration)
        {
            elapsed += Time.deltaTime;
            for (int i = 0; i < characters.Count; i++)
            {
                RectTransform character = characters[i];
                if (character == null)
                {
                    continue;
                }

                float localElapsed = elapsed - enterStagger * i;
                float t = enterDuration <= 0f ? 1f : Mathf.Clamp01(localElapsed / enterDuration);
                float eased = 1f - Mathf.Pow(1f - t, 3f);
                character.anchoredPosition = Vector2.LerpUnclamped(
                    targetPositions[i] + Vector2.down * enterOffsetY,
                    targetPositions[i],
                    eased);
                character.localScale = Vector3.LerpUnclamped(
                    targetScales[i] * enterInitialScale,
                    targetScales[i],
                    eased);
                if (canvasGroups[i] != null)
                {
                    canvasGroups[i].alpha = eased;
                }
            }

            yield return null;
        }

        for (int i = 0; i < characters.Count; i++)
        {
            if (characters[i] == null)
            {
                continue;
            }

            characters[i].anchoredPosition = targetPositions[i];
            characters[i].localScale = targetScales[i];
            if (canvasGroups[i] != null)
            {
                canvasGroups[i].alpha = 1f;
            }
        }

        _enterCoroutine = null;
        Physics2D.SyncTransforms();
    }

    public IEnumerator DisappearCharacter(int articleIndex, float duration = 0.2f)
    {
        if (!TryGetCharacter(articleIndex, out RectTransform character) || character == null)
        {
            yield break;
        }

        CanvasGroup canvasGroup = character.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = character.gameObject.AddComponent<CanvasGroup>();
        }

        float startAlpha = canvasGroup.alpha;
        if (duration <= 0f)
        {
            canvasGroup.alpha = 0f;
            character.gameObject.SetActive(false);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            canvasGroup.alpha = Mathf.Lerp(startAlpha, 0f, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        canvasGroup.alpha = 0f;
        character.gameObject.SetActive(false);
    }

    /// <summary>
    /// 隐藏当前句中、指定可验证字符之后、下一个可验证字符之前的连续非可验证字符。
    /// 标点不会进入 JudgeEngine，只在前一个可验证字符成功后自动消失。
    /// </summary>
    public IEnumerator DisappearNonTypeableCharactersAfter(int articleIndex, float duration = 0.2f)
    {
        if (ArticleData == null || ArticleData.ContentUnits == null ||
            !ArticleData.TryGetSentence(SentenceIndex, out SentenceFocusSentenceRange sentence) ||
            sentence == null)
        {
            yield break;
        }

        for (int i = 0; i < ArticleData.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = ArticleData.ContentUnits[i];
            if (unit == null || unit.articleIndex != articleIndex)
            {
                continue;
            }

            for (int j = i + 1; j < ArticleData.ContentUnits.Count; j++)
            {
                SentenceFocusContentUnit following = ArticleData.ContentUnits[j];
                if (following == null || following.articleIndex > sentence.endArticleIndex)
                {
                    break;
                }

                if (following.articleIndex < sentence.startArticleIndex)
                {
                    continue;
                }

                if (following.isTypeable)
                {
                    break;
                }

                yield return DisappearCharacter(following.articleIndex, duration);
            }

            yield break;
        }
    }

    public SentenceFocusContentUnit GetFirstUnverifiedUnit(HashSet<int> verifiedIndices)
    {
        for (int i = 0; i < _typeableUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = _typeableUnits[i];
            if (unit != null && (verifiedIndices == null || !verifiedIndices.Contains(unit.articleIndex)))
            {
                return unit;
            }
        }
        return null;
    }

    private static void ArrangeCharacters(List<RectTransform> characters, SentenceFocusCurrentSentenceStyleAsset style)
    {
        if (characters == null || characters.Count == 0 || style == null)
        {
            return;
        }

        float totalCharacterWidth = 0f;
        for (int i = 0; i < characters.Count; i++)
        {
            LayoutElement element = characters[i] != null ? characters[i].GetComponent<LayoutElement>() : null;
            totalCharacterWidth += element != null ? element.preferredWidth : 0f;
        }

        float containerWidth = characters[0].parent is RectTransform parent ? parent.rect.width : totalCharacterWidth;
        float containerHeight = characters[0].parent is RectTransform heightParent ? heightParent.rect.height : style.FontSize * 1.25f;
        float baseSpacing = style.CharacterSpacing;
        float availableExtra = Mathf.Max(0f, containerWidth - totalCharacterWidth - baseSpacing * Mathf.Max(0, characters.Count - 1));
        bool distribute = HasHorizontal(style.Alignment, TextAlignmentOptions.Justified) || HasHorizontal(style.Alignment, TextAlignmentOptions.Flush);
        float spacing = distribute && characters.Count > 1
            ? baseSpacing + availableExtra / (characters.Count - 1)
            : baseSpacing;
        float lineWidth = totalCharacterWidth + spacing * Mathf.Max(0, characters.Count - 1);
        float cursor = CalculateStart(containerWidth, lineWidth, style.Alignment);
        float y = CalculateVerticalOffset(containerHeight, style.FontSize, style.Alignment);

        for (int i = 0; i < characters.Count; i++)
        {
            RectTransform character = characters[i];
            if (character == null)
            {
                continue;
            }

            LayoutElement element = character.GetComponent<LayoutElement>();
            float width = element != null ? element.preferredWidth : 0f;
            character.anchorMin = new Vector2(0.5f, 0.5f);
            character.anchorMax = new Vector2(0.5f, 0.5f);
            character.pivot = new Vector2(0.5f, 0.5f);
            character.anchoredPosition = new Vector2(cursor + width * 0.5f, y);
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

    private static void SyncCharacterCollider(RectTransform character)
    {
        if (character == null)
        {
            return;
        }

        BoxCollider2D collider = character.GetComponent<BoxCollider2D>();
        if (collider == null)
        {
            collider = character.gameObject.AddComponent<BoxCollider2D>();
        }

        collider.offset = Vector2.zero;
        collider.size = character.rect.size;
        collider.isTrigger = true;

        Rigidbody2D body = character.GetComponent<Rigidbody2D>();
        if (body == null)
        {
            body = character.gameObject.AddComponent<Rigidbody2D>();
        }

        body.bodyType = RigidbodyType2D.Static;
        body.gravityScale = 0f;
        body.simulated = true;
        body.collisionDetectionMode = CollisionDetectionMode2D.Discrete;
    }

    private static void SyncCharacterColliders(List<RectTransform> characters)
    {
        if (characters == null)
        {
            return;
        }

        for (int i = 0; i < characters.Count; i++)
        {
            SyncCharacterCollider(characters[i]);
        }
    }

    private RectTransform CreateCharacter(SentenceFocusContentUnit unit, SentenceFocusCurrentSentenceStyleAsset style)
    {
        GameObject root = new GameObject("CurrentCharacter_" + unit.articleIndex, typeof(RectTransform));
        root.transform.SetParent(EnsureConveyorTextContent(), false);
        RectTransform rect = root.GetComponent<RectTransform>();
        LayoutElement element = root.AddComponent<LayoutElement>();
        element.ignoreLayout = true;

        CanvasGroup canvasGroup = root.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 1f;

        TextMeshProUGUI text = root.AddComponent<TextMeshProUGUI>();
        text.font = style.Font;
        text.fontSize = style.FontSize;
        text.characterSpacing = style.CharacterSpacing;
        text.lineSpacing = style.LineSpacing;
        // 外层控制器负责整句的对齐；单字 TMP 只使用稳定的左侧中线基准，避免二次偏移。
        text.alignment = TextAlignmentOptions.MidlineLeft;
        text.color = style.TextColor;
        text.textWrappingMode = TextWrappingModes.NoWrap;
        text.overflowMode = TextOverflowModes.Overflow;
        text.text = unit.text;

        float preferredWidth = Mathf.Max(1f, text.GetPreferredValues(unit.text, 0f, 0f).x);
        element.minWidth = preferredWidth;
        element.preferredWidth = preferredWidth;
        element.minHeight = Mathf.Max(1f, style.FontSize * 1.25f);
        element.preferredHeight = element.minHeight;
        rect.sizeDelta = new Vector2(preferredWidth, element.preferredHeight);
        SyncCharacterCollider(rect);
        return rect;
    }

    private RectTransform EnsureConveyorTextContent()
    {
        if (sentenceContainer == null)
        {
            return null;
        }

        bool createdOrReparented = false;
        if (conveyorTextContent == null)
        {
            Transform existing = sentenceContainer.Find("ConveyorTextContent");
            if (existing != null)
            {
                conveyorTextContent = existing as RectTransform;
            }
        }

        if (conveyorTextContent == null)
        {
            GameObject contentObject = new GameObject("ConveyorTextContent", typeof(RectTransform));
            conveyorTextContent = contentObject.GetComponent<RectTransform>();
            conveyorTextContent.SetParent(sentenceContainer, false);
            createdOrReparented = true;
        }
        else if (conveyorTextContent.parent != sentenceContainer)
        {
            conveyorTextContent.SetParent(sentenceContainer, false);
            createdOrReparented = true;
        }

        if (createdOrReparented)
        {
            conveyorTextContent.anchorMin = new Vector2(0.5f, 0.5f);
            conveyorTextContent.anchorMax = new Vector2(0.5f, 0.5f);
            conveyorTextContent.pivot = new Vector2(0.5f, 0.5f);
            conveyorTextContent.anchoredPosition = Vector2.zero;
            conveyorTextContent.sizeDelta = sentenceContainer.rect.size;
            conveyorTextContent.localRotation = Quaternion.identity;
            conveyorTextContent.localScale = Vector3.one;
        }

        return conveyorTextContent;
    }

    private void ClearCharacters()
    {
        foreach (RectTransform character in _characters.Values)
        {
            if (character != null)
            {
                Destroy(character.gameObject);
            }
        }
        _characters.Clear();
    }
}
