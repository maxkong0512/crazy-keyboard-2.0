using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// Sentence Focus 模式的当前句运行时显示控制器。
/// 它只负责根据 ArticleData.Sentences 生成当前句视图和布局，不负责判断输入。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class CurrentSentenceDisplayController : MonoBehaviour
{
    [Header("数据")]
    [SerializeField] private ArticleData articleData;
    [SerializeField, Min(0)] private int currentSentenceIndex;

    [Header("布局")]
    [SerializeField] private CurrentSentenceLayoutAsset layout;
    [SerializeField] private RectTransform characterContainer;
    [SerializeField] private bool buildOnStart = true;
    [SerializeField] private bool includeNonTypeableCharacters = true;

    [Header("生成的字符")]
    [SerializeField] private List<SentenceCharacterView> generatedCharacters = new List<SentenceCharacterView>();
    [SerializeField] private List<SentenceCharacterView> typeableCharacters = new List<SentenceCharacterView>();

    private RectTransform _rootRectTransform;
    private readonly Dictionary<int, SentenceCharacterView> _charactersByArticleIndex = new Dictionary<int, SentenceCharacterView>();
    private Coroutine _animationCoroutine;

    public ArticleData ArticleData => articleData;
    public CurrentSentenceLayoutAsset Layout => layout;
    public int CurrentSentenceIndex => currentSentenceIndex;
    public IReadOnlyList<SentenceCharacterView> GeneratedCharacters => generatedCharacters;
    public IReadOnlyList<SentenceCharacterView> TypeableCharacters => typeableCharacters;
    public SentenceCharacterView FirstTypeableCharacter => typeableCharacters.Count == 0 ? null : typeableCharacters[0];

    private void Awake()
    {
        _rootRectTransform = GetComponent<RectTransform>();
        EnsureCharacterContainer();
    }

    private void Start()
    {
        if (buildOnStart && articleData != null)
        {
            LoadSentence(articleData, currentSentenceIndex);
        }
    }

    public void LoadArticle(ArticleData newArticleData, int sentenceIndex = 0)
    {
        articleData = newArticleData;
        currentSentenceIndex = Mathf.Max(0, sentenceIndex);
        LoadSentence(articleData, currentSentenceIndex);
    }

    public bool LoadSentence(ArticleData sourceArticle, int sentenceIndex)
    {
        if (sourceArticle == null || sourceArticle.Sentences == null || sourceArticle.Sentences.Count == 0)
        {
            ClearSentence();
            return false;
        }

        if (sentenceIndex < 0 || sentenceIndex >= sourceArticle.Sentences.Count)
        {
            Debug.LogWarning($"CurrentSentenceDisplayController：句子索引 {sentenceIndex} 超出范围。", this);
            ClearSentence();
            return false;
        }

        articleData = sourceArticle;
        currentSentenceIndex = sentenceIndex;
        ClearSentence();
        ApplyLayoutToContainer();

        ArticleSentenceRange sentence = sourceArticle.Sentences[sentenceIndex];
        for (int i = 0; i < sourceArticle.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = sourceArticle.ContentUnits[i];
            if (unit == null || unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex)
            {
                continue;
            }

            if (!includeNonTypeableCharacters && !unit.isTypeable)
            {
                continue;
            }

            SentenceCharacterView character = CreateCharacterView(unit);
            generatedCharacters.Add(character);
            _charactersByArticleIndex[unit.articleIndex] = character;

            if (unit.isTypeable)
            {
                typeableCharacters.Add(character);
            }
        }

        LayoutCharacters();
        PlayEnterAnimation();
        return generatedCharacters.Count > 0;
    }

    public bool LoadCurrentSentenceFromArticle(ArticleData sourceArticle, int sentenceIndex)
    {
        return LoadSentence(sourceArticle, sentenceIndex);
    }

    public bool TryGetCharacter(int articleIndex, out SentenceCharacterView character)
    {
        return _charactersByArticleIndex.TryGetValue(articleIndex, out character) && character != null;
    }

    public SentenceCharacterView GetCharacter(int articleIndex)
    {
        SentenceCharacterView character;
        return TryGetCharacter(articleIndex, out character) ? character : null;
    }

    public bool TryLoadNextSentence()
    {
        if (articleData == null || articleData.Sentences == null)
        {
            return false;
        }

        int nextIndex = currentSentenceIndex + 1;
        return nextIndex < articleData.Sentences.Count && LoadSentence(articleData, nextIndex);
    }

    public void ClearSentence()
    {
        if (_animationCoroutine != null)
        {
            StopCoroutine(_animationCoroutine);
            _animationCoroutine = null;
        }

        if (characterContainer != null)
        {
            for (int i = characterContainer.childCount - 1; i >= 0; i--)
            {
                GameObject child = characterContainer.GetChild(i).gameObject;
                if (Application.isPlaying)
                {
                    Destroy(child);
                }
                else
                {
                    DestroyImmediate(child);
                }
            }
        }

        generatedCharacters.Clear();
        typeableCharacters.Clear();
        _charactersByArticleIndex.Clear();
    }

    private void EnsureCharacterContainer()
    {
        if (characterContainer != null)
        {
            return;
        }

        GameObject container = new GameObject("GeneratedCurrentSentence", typeof(RectTransform));
        characterContainer = container.GetComponent<RectTransform>();
        characterContainer.SetParent(transform, false);
        characterContainer.anchorMin = new Vector2(0.5f, 0.5f);
        characterContainer.anchorMax = new Vector2(0.5f, 0.5f);
        characterContainer.pivot = new Vector2(0.5f, 0.5f);
        characterContainer.anchoredPosition = Vector2.zero;
    }

    private void ApplyLayoutToContainer()
    {
        if (layout == null || characterContainer == null)
        {
            return;
        }

        if (_rootRectTransform != null)
        {
            _rootRectTransform.sizeDelta = layout.ContainerSize;
            _rootRectTransform.anchoredPosition = layout.ContainerAnchoredPosition;
        }

        characterContainer.sizeDelta = layout.ContainerSize;
        characterContainer.anchoredPosition = layout.CenterOffset;
    }

    private SentenceCharacterView CreateCharacterView(ArticleContentUnit unit)
    {
        GameObject slotObject = new GameObject($"CharacterSlot_{unit.articleIndex}", typeof(RectTransform));
        RectTransform slotRect = slotObject.GetComponent<RectTransform>();
        slotRect.SetParent(characterContainer, false);

        GameObject visualObject = new GameObject("CharacterVisual", typeof(RectTransform));
        RectTransform visualRect = visualObject.GetComponent<RectTransform>();
        visualRect.SetParent(slotRect, false);
        visualRect.anchorMin = Vector2.zero;
        visualRect.anchorMax = Vector2.one;
        visualRect.offsetMin = Vector2.zero;
        visualRect.offsetMax = Vector2.zero;

        TextMeshProUGUI textView = visualObject.AddComponent<TextMeshProUGUI>();
        textView.text = unit.text ?? string.Empty;
        textView.alignment = TextAlignmentOptions.Center;
        textView.raycastTarget = false;
        ApplyTextStyle(textView);

        visualObject.AddComponent<CharacterHitEffect>();
        SentenceCharacterView character = slotObject.AddComponent<SentenceCharacterView>();
        character.Configure(unit.articleIndex, unit.text);
        return character;
    }

    private void ApplyTextStyle(TMP_Text textView)
    {
        if (layout == null)
        {
            return;
        }

        if (layout.Font != null)
        {
            textView.font = layout.Font;
        }

        textView.fontSize = layout.FontSize;
        textView.color = layout.TextColor;
    }

    private void LayoutCharacters()
    {
        if (layout == null || characterContainer == null)
        {
            return;
        }

        Vector2 slotSize = layout.CharacterSlotSize;
        float spacing = layout.CharacterSpacing;
        bool vertical = layout.Direction == CurrentSentenceLayoutAsset.FlowDirection.TopToBottom;
        float totalLength = Mathf.Max(0f, generatedCharacters.Count * (vertical ? slotSize.y : slotSize.x) + Mathf.Max(0, generatedCharacters.Count - 1) * spacing);
        float cursor = -totalLength * 0.5f;

        for (int i = 0; i < generatedCharacters.Count; i++)
        {
            SentenceCharacterView character = generatedCharacters[i];
            RectTransform slot = character.SlotRectTransform;
            if (slot == null)
            {
                continue;
            }

            slot.anchorMin = new Vector2(0.5f, 0.5f);
            slot.anchorMax = new Vector2(0.5f, 0.5f);
            slot.pivot = new Vector2(0.5f, 0.5f);
            slot.sizeDelta = slotSize;

            float length = vertical ? slotSize.y : slotSize.x;
            float center = cursor + length * 0.5f;
            if (vertical)
            {
                float y = layout.Direction == CurrentSentenceLayoutAsset.FlowDirection.TopToBottom ? -center : center;
                slot.anchoredPosition = new Vector2(0f, y);
            }
            else
            {
                float x = layout.Direction == CurrentSentenceLayoutAsset.FlowDirection.RightToLeft ? -center : center;
                slot.anchoredPosition = new Vector2(x, 0f);
            }

            cursor += length + spacing;
        }
    }

    private void PlayEnterAnimation()
    {
        if (layout == null || layout.Animation == CurrentSentenceLayoutAsset.EnterAnimation.None)
        {
            return;
        }

        if (_animationCoroutine != null)
        {
            StopCoroutine(_animationCoroutine);
        }

        _animationCoroutine = StartCoroutine(EnterAnimationRoutine());
    }

    private IEnumerator EnterAnimationRoutine()
    {
        float duration = Mathf.Max(0.001f, layout.AnimationDuration);
        float initialScale = Mathf.Max(0f, layout.InitialScale);
        List<CanvasGroup> groups = new List<CanvasGroup>();
        List<Transform> transforms = new List<Transform>();

        for (int i = 0; i < generatedCharacters.Count; i++)
        {
            SentenceCharacterView character = generatedCharacters[i];
            if (character == null || character.CharacterVisual == null)
            {
                continue;
            }

            Transform visual = character.CharacterVisual;
            transforms.Add(visual);
            visual.localScale = layout.Animation == CurrentSentenceLayoutAsset.EnterAnimation.FadeIn ? Vector3.one : Vector3.one * initialScale;

            CanvasGroup group = visual.GetComponent<CanvasGroup>();
            if (group == null)
            {
                group = visual.gameObject.AddComponent<CanvasGroup>();
            }

            groups.Add(group);
            group.alpha = layout.Animation == CurrentSentenceLayoutAsset.EnterAnimation.ScaleIn ? 1f : 0f;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            for (int i = 0; i < transforms.Count; i++)
            {
                if (layout.Animation != CurrentSentenceLayoutAsset.EnterAnimation.FadeIn)
                {
                    transforms[i].localScale = Vector3.Lerp(Vector3.one * initialScale, Vector3.one, normalized);
                }

                if (layout.Animation != CurrentSentenceLayoutAsset.EnterAnimation.ScaleIn)
                {
                    groups[i].alpha = normalized;
                }
            }

            yield return null;
        }

        for (int i = 0; i < transforms.Count; i++)
        {
            transforms[i].localScale = Vector3.one;
            groups[i].alpha = 1f;
        }

        _animationCoroutine = null;
    }
}
