using System.Collections.Generic;
using TMPro;
using UnityEngine;

public sealed class ForwardStrikeSentenceController : MonoBehaviour
{
    [SerializeField, HideInInspector] private SentenceFocusArticleData articleData;
    [SerializeField] private SentenceFocusArticleLoader articleLoader;
    [SerializeField] private SentenceFocusCurrentSentenceStyleAsset style;
    [SerializeField] private RectTransform contentRoot;
    [SerializeField] private TMP_Text characterTemplate;
    [SerializeField] private ForwardStrikePinyinHintController pinyinHintController;
    [SerializeField] private int sentenceIndex;
    [SerializeField] private float characterSpacing = 8f;
    [SerializeField] private float baselineY;
    [SerializeField, Min(0f)] private float leftPadding = 20f;
    [Header("Attack Impact")]
    [SerializeField, Min(1f)] private float impactPulseScale = 1.15f;
    [SerializeField] private bool logImpactEvents = true;

    private readonly List<ForwardStrikeTextCharacter> characters = new List<ForwardStrikeTextCharacter>();
    private readonly Dictionary<int, ForwardStrikeTextCharacter> byArticleIndex = new Dictionary<int, ForwardStrikeTextCharacter>();
    private readonly HashSet<int> verifiedIndices = new HashSet<int>();
    private ForwardStrikeTextCharacter activeImpactTarget;
    private ForwardStrikeFighterController impactFighter;

    public SentenceFocusArticleData ArticleData => articleData;
    public int SentenceIndex => sentenceIndex;
    public IReadOnlyList<ForwardStrikeTextCharacter> Characters => characters;

    /// <summary>
    /// 由 Fighter 攻击动画挥击帧调用。只让 Fighter 前方最近的一个未隐藏字符受击，
    /// 不修改验证集合、字符可输入状态或 Fighter 目标。
    /// </summary>
    public void PlayAttackImpact(ForwardStrikeFighterController fighter, float fighterWorldX)
    {
        ForwardStrikeTextCharacter target = FindAttackTarget(fighterWorldX);
        if (logImpactEvents)
        {
            string targetName = target == null
                ? "<none>"
                : $"{target.Text}[{target.ArticleIndex}]";
            Debug.Log($"[ForwardStrikeImpact] TARGET fighterX={fighterWorldX:F3} target={targetName}", this);
        }

        if (target != null)
        {
            StopAttackImpact();
            activeImpactTarget = target;
            impactFighter = fighter;
            if (impactFighter != null)
            {
                impactFighter.BecameIdle += HandleImpactFighterBecameIdle;
                impactFighter.AnimatorBecameIdle += HandleImpactFighterBecameIdle;
            }
            activeImpactTarget.BeginImpactHold(impactPulseScale);
        }
    }

    public void StopAttackImpact()
    {
        if (impactFighter != null)
        {
            impactFighter.BecameIdle -= HandleImpactFighterBecameIdle;
            impactFighter.AnimatorBecameIdle -= HandleImpactFighterBecameIdle;
            impactFighter = null;
        }

        if (activeImpactTarget != null)
        {
            activeImpactTarget.EndImpactHold();
            activeImpactTarget = null;
        }
    }

    private void HandleImpactFighterBecameIdle()
    {
        StopAttackImpact();
    }

    private ForwardStrikeTextCharacter FindAttackTarget(float fighterWorldX)
    {
        ForwardStrikeTextCharacter forwardTarget = null;
        ForwardStrikeTextCharacter nearestTarget = null;
        float nearestForwardDistance = float.MaxValue;
        float nearestDistance = float.MaxValue;

        for (int i = 0; i < characters.Count; i++)
        {
            ForwardStrikeTextCharacter character = characters[i];
            if (character == null || character.IsHidden || !character.gameObject.activeInHierarchy)
            {
                continue;
            }

            float deltaX = character.transform.position.x - fighterWorldX;
            float distance = Mathf.Abs(deltaX);
            if (distance < nearestDistance)
            {
                nearestDistance = distance;
                nearestTarget = character;
            }

            if (deltaX >= -0.01f && deltaX < nearestForwardDistance)
            {
                nearestForwardDistance = deltaX;
                forwardTarget = character;
            }
        }

        return forwardTarget != null ? forwardTarget : nearestTarget;
    }

    private void Awake()
    {
        if (articleLoader == null)
        {
            articleLoader = FindFirstObjectByType<SentenceFocusArticleLoader>();
        }
        if (pinyinHintController == null)
        {
            pinyinHintController = FindFirstObjectByType<ForwardStrikePinyinHintController>();
        }
    }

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
        if (articleData == null && articleLoader != null)
        {
            articleData = articleLoader.ArticleData;
        }
    }

    private void HandleArticleLoaded(SentenceFocusArticleData article, SentenceFocusLayoutAsset layout)
    {
        articleData = article;
    }

    public void LoadSentence(SentenceFocusArticleData data, int index)
    {
        articleData = data;
        sentenceIndex = index;
        verifiedIndices.Clear();
        ClearCharacters();
        if (pinyinHintController != null)
        {
            pinyinHintController.ClearHints();
        }

        if (articleData == null || contentRoot == null || !articleData.TryGetSentence(index, out SentenceFocusSentenceRange sentence))
        {
            return;
        }

        Canvas.ForceUpdateCanvases();
        float layoutStart = -contentRoot.rect.width * 0.5f + leftPadding;
        float cursor = layoutStart;
        for (int i = 0; i < articleData.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = articleData.ContentUnits[i];
            if (unit == null || unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex)
            {
                continue;
            }

            ForwardStrikeTextCharacter character = CreateCharacter(unit);
            RectTransform rect = character.transform as RectTransform;
            if (rect != null)
            {
                float width = Mathf.Max(1f, rect.rect.width);
                rect.anchorMin = new Vector2(0.5f, 0.5f);
                rect.anchorMax = new Vector2(0.5f, 0.5f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(cursor + width * 0.5f, baselineY);
                cursor += width + characterSpacing;
            }
            characters.Add(character);
            byArticleIndex[unit.articleIndex] = character;
            if (pinyinHintController != null && unit.isTypeable)
            {
                pinyinHintController.CreateHint(
                    character.transform as RectTransform,
                    unit.standardPinyin,
                    unit.articleIndex);
            }
        }

        // 当前句过长时，按“容器宽度 / 当前句总宽度”整体缩小，保持左侧起点不变。
        // 比例大于等于 1 表示句子没有超出容器，不进行任何缩放。
        float sentenceWidth = characters.Count > 0
            ? cursor - layoutStart - characterSpacing
            : 0f;
        float containerWidth = contentRoot.rect.width;
        if (sentenceWidth > 0f && containerWidth > 0f)
        {
            float sentenceScale = containerWidth / sentenceWidth;
            if (sentenceScale < 1f)
            {
                ApplySentenceScale(layoutStart, sentenceScale);
            }
        }
    }

    public List<JudgeTargetCharacter> BuildRemainingTargets()
    {
        List<JudgeTargetCharacter> targets = new List<JudgeTargetCharacter>();
        if (articleData == null || !articleData.TryGetSentence(sentenceIndex, out SentenceFocusSentenceRange sentence))
        {
            return targets;
        }

        for (int i = 0; i < articleData.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = articleData.ContentUnits[i];
            if (unit == null || !unit.isTypeable ||
                unit.articleIndex < sentence.startArticleIndex || unit.articleIndex > sentence.endArticleIndex ||
                verifiedIndices.Contains(unit.articleIndex))
            {
                continue;
            }
            targets.Add(new JudgeTargetCharacter(unit.text, unit.standardPinyin, unit.articleIndex));
        }
        return targets;
    }

    public bool ApplyResult(JudgeBatchResult result, out int lastAcceptedArticleIndex)
    {
        lastAcceptedArticleIndex = -1;
        bool hasFailure = false;
        if (result == null || result.characterResults == null)
        {
            return false;
        }

        for (int i = 0; i < result.characterResults.Count; i++)
        {
            JudgeCharacterResult item = result.characterResults[i];
            if (item == null)
            {
                continue;
            }

            if (item.verdict == JudgeVerdict.PASS || item.verdict == JudgeVerdict.FUZZY_PASS)
            {
                verifiedIndices.Add(item.articleIndex);
                lastAcceptedArticleIndex = Mathf.Max(lastAcceptedArticleIndex, item.articleIndex);
                FadeCharacterAndFollowingPunctuation(item.articleIndex);
            }
            else if (item.verdict == JudgeVerdict.FAIL)
            {
                hasFailure = true;
                if (byArticleIndex.TryGetValue(item.articleIndex, out ForwardStrikeTextCharacter failed))
                {
                    failed.PulseFailure();
                }
            }
        }

        return !hasFailure && lastAcceptedArticleIndex >= 0;
    }

    public bool TryGetCharacterPosition(int articleIndex, out Vector3 position)
    {
        if (byArticleIndex.TryGetValue(articleIndex, out ForwardStrikeTextCharacter character) && character != null)
        {
            position = character.transform.position;
            return true;
        }
        position = Vector3.zero;
        return false;
    }

    /// <summary>
    /// 获取 Fighter 的目标位置。若通过的可输入字符后紧跟标点，使用连续标点中最后一个标点的 X；
    /// 标点仍然不参与验证，句子是否完成由调用方单独判断。
    /// </summary>
    public bool TryGetFighterTargetPosition(int articleIndex, out Vector3 position)
    {
        position = Vector3.zero;
        if (articleData == null || !articleData.TryGetSentence(sentenceIndex, out SentenceFocusSentenceRange sentence))
        {
            return false;
        }

        int unitPosition = -1;
        for (int i = 0; i < articleData.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit unit = articleData.ContentUnits[i];
            if (unit != null && unit.articleIndex == articleIndex)
            {
                unitPosition = i;
                break;
            }
        }

        if (unitPosition < 0 || !TryGetCharacterPosition(articleIndex, out position))
        {
            return false;
        }

        Vector3 punctuationPosition = position;
        bool foundPunctuation = false;
        for (int i = unitPosition + 1; i < articleData.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit following = articleData.ContentUnits[i];
            if (following == null || following.articleIndex < sentence.startArticleIndex || following.articleIndex > sentence.endArticleIndex)
            {
                break;
            }
            if (following.isTypeable)
            {
                break;
            }

            if (byArticleIndex.TryGetValue(following.articleIndex, out ForwardStrikeTextCharacter punctuation) && punctuation != null)
            {
                punctuationPosition = punctuation.transform.position;
                foundPunctuation = true;
            }
        }

        if (foundPunctuation)
        {
            position = punctuationPosition;
        }
        return true;
    }

    public bool IsSentenceComplete()
    {
        return BuildRemainingTargets().Count == 0;
    }

    private void FadeCharacterAndFollowingPunctuation(int articleIndex)
    {
        if (byArticleIndex.TryGetValue(articleIndex, out ForwardStrikeTextCharacter character) && character != null)
        {
            character.FadeOut();
        }

        if (articleData == null || !articleData.TryGetSentence(sentenceIndex, out SentenceFocusSentenceRange sentence))
        {
            return;
        }

        int unitPosition = -1;
        for (int i = 0; i < articleData.ContentUnits.Count; i++)
        {
            if (articleData.ContentUnits[i] != null && articleData.ContentUnits[i].articleIndex == articleIndex)
            {
                unitPosition = i;
                break;
            }
        }
        if (unitPosition < 0)
        {
            return;
        }

        for (int i = unitPosition + 1; i < articleData.ContentUnits.Count; i++)
        {
            SentenceFocusContentUnit following = articleData.ContentUnits[i];
            if (following == null || following.articleIndex > sentence.endArticleIndex || following.articleIndex < sentence.startArticleIndex)
            {
                break;
            }
            if (following.isTypeable)
            {
                break;
            }
            if (byArticleIndex.TryGetValue(following.articleIndex, out ForwardStrikeTextCharacter punctuation))
            {
                punctuation.FadeOut();
            }
        }
    }

    private ForwardStrikeTextCharacter CreateCharacter(SentenceFocusContentUnit unit)
    {
        TMP_Text text;
        if (characterTemplate != null)
        {
            text = Instantiate(characterTemplate, contentRoot);
            text.gameObject.SetActive(true);
        }
        else
        {
            GameObject objectRoot = new GameObject("ForwardStrikeCharacter_" + unit.articleIndex, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
            objectRoot.transform.SetParent(contentRoot, false);
            text = objectRoot.GetComponent<TextMeshProUGUI>();
            if (style != null)
            {
                text.font = style.Font;
                text.fontSize = style.FontSize;
                text.characterSpacing = style.CharacterSpacing;
                text.lineSpacing = style.LineSpacing;
                text.alignment = TextAlignmentOptions.MidlineLeft;
                text.color = style.TextColor;
            }
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.overflowMode = TextOverflowModes.Overflow;
        }

        text.text = unit.text ?? string.Empty;
        text.ForceMeshUpdate();
        RectTransform rect = text.transform as RectTransform;
        if (rect != null)
        {
            rect.sizeDelta = new Vector2(Mathf.Max(1f, text.preferredWidth), Mathf.Max(1f, style == null ? 60f : style.FontSize * 1.25f));
        }

        ForwardStrikeTextCharacter result = text.GetComponent<ForwardStrikeTextCharacter>();
        if (result == null)
        {
            result = text.gameObject.AddComponent<ForwardStrikeTextCharacter>();
        }
        result.Initialize(unit.text, unit.articleIndex, unit.isTypeable);
        return result;
    }

    private void ApplySentenceScale(float layoutStart, float sentenceScale)
    {
        for (int i = 0; i < characters.Count; i++)
        {
            ForwardStrikeTextCharacter character = characters[i];
            if (character == null)
            {
                continue;
            }

            RectTransform rect = character.transform as RectTransform;
            if (rect == null)
            {
                continue;
            }

            Vector2 position = rect.anchoredPosition;
            position.x = layoutStart + (position.x - layoutStart) * sentenceScale;
            rect.anchoredPosition = position;
            rect.localScale *= sentenceScale;
        }
    }

    private void ClearCharacters()
    {
        StopAttackImpact();
        for (int i = contentRoot == null ? 0 : contentRoot.childCount - 1; i >= 0; i--)
        {
            Destroy(contentRoot.GetChild(i).gameObject);
        }
        characters.Clear();
        byArticleIndex.Clear();
    }
}
