using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 当前句单行文字的传送带控制器。
/// 已验证字符进入队列；队列越长，SentenceContent 向左滚动的目标速度越高。
/// </summary>
public sealed class SentenceFocusConveyorController : MonoBehaviour
{
    [Header("引用")]
    [SerializeField] private SentenceFocusCurrentSentenceController currentSentenceController;
    [Tooltip("整行文字容器。为空时自动使用当前句控制器的 Sentence Container。")]
    [SerializeField] private RectTransform sentenceContent;
    [Tooltip("可视区域。为空时自动使用 SentenceContent 的父级。建议挂载 RectMask2D。")]
    [SerializeField] private RectTransform sentenceViewport;

    [Header("传送带速度")]
    [SerializeField, Min(0f)] private float baseScrollSpeed = 1.5f;
    [SerializeField, Min(0f)] private float speedPerQueuedCharacter = 0.35f;
    [SerializeField, Min(0f)] private float maxScrollSpeed = 8f;
    [SerializeField, Min(0.01f)] private float acceleration = 12f;
    [SerializeField, Min(0.01f)] private float deceleration = 16f;
    [SerializeField, Min(0f)] private float stopSpeedThreshold = 0.01f;

    [Header("左侧淡出")]
    [SerializeField, Min(0f)] private float fadeStartDistance = 1.2f;
    [SerializeField, Min(0.001f)] private float fadeEndDistance = 0.05f;
    [SerializeField] private AnimationCurve fadeCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
    [SerializeField] private bool addRectMask2DIfMissing = true;

    private sealed class PendingCharacter
    {
        public int articleIndex;
        public RectTransform transform;
        public CanvasGroup canvasGroup;
        public float originalAlpha = 1f;
    }

    private readonly Queue<PendingCharacter> _pendingCharacters = new Queue<PendingCharacter>();
    private readonly HashSet<int> _queuedIndices = new HashSet<int>();
    private readonly HashSet<int> _verifiedIndices = new HashSet<int>();
    private float _currentSpeed;
    private bool _sentenceCompleteRequested;
    private bool _initialized;

    public int PendingCount => _pendingCharacters.Count;
    public bool HasPendingItems => _pendingCharacters.Count > 0;
    public float CurrentSpeed => _currentSpeed;
    public float TargetSpeed => CalculateTargetSpeed();

    private void Awake()
    {
        ResolveReferences();
        EnsureViewportMask();
    }

    private void OnEnable()
    {
        if (currentSentenceController != null)
        {
            currentSentenceController.SentenceLoaded += HandleSentenceLoaded;
        }
    }

    private void OnDisable()
    {
        if (currentSentenceController != null)
        {
            currentSentenceController.SentenceLoaded -= HandleSentenceLoaded;
        }
    }

    private void Update()
    {
        ResolveReferences();
        if (sentenceContent == null || sentenceViewport == null)
        {
            return;
        }

        float targetSpeed = CalculateTargetSpeed();
        float changeRate = targetSpeed > _currentSpeed ? acceleration : deceleration;
        _currentSpeed = Mathf.MoveTowards(_currentSpeed, targetSpeed, changeRate * Time.deltaTime);
        if (_currentSpeed < stopSpeedThreshold)
        {
            _currentSpeed = 0f;
        }

        if (_currentSpeed > 0f)
        {
            sentenceContent.anchoredPosition += Vector2.left * (_currentSpeed * Time.deltaTime);
        }

        ClampAtFirstUnverifiedCharacter();

        UpdatePendingCharacters();
    }

    public void Initialize(SentenceFocusCurrentSentenceController controller)
    {
        if (currentSentenceController != null)
        {
            currentSentenceController.SentenceLoaded -= HandleSentenceLoaded;
        }

        currentSentenceController = controller;
        if (currentSentenceController != null)
        {
            sentenceContent = currentSentenceController.ConveyorTextContent;
        }
        ResolveReferences();
        EnsureViewportMask();
        if (currentSentenceController != null)
        {
            currentSentenceController.SentenceLoaded += HandleSentenceLoaded;
        }
        _initialized = true;
    }

    public void EnqueueAccepted(IReadOnlyList<JudgeCharacterResult> acceptedResults)
    {
        ResolveReferences();
        if (acceptedResults == null || currentSentenceController == null)
        {
            return;
        }

        for (int i = 0; i < acceptedResults.Count; i++)
        {
            JudgeCharacterResult result = acceptedResults[i];
            if (result == null || !_verifiedIndices.Add(result.articleIndex))
            {
                continue;
            }

            if (!EnqueueCharacter(result.articleIndex))
            {
                _verifiedIndices.Remove(result.articleIndex);
                continue;
            }

            // 标点不参与 JudgeEngine，但应跟随前一个已验证文字进入同一传送带队列。
            EnqueueFollowingNonTypeableCharacters(result.articleIndex);
        }

        SentenceFocusDataFlowLogger.LogFlow(
            "CONVEYOR_ENQUEUE count=" + (acceptedResults != null ? acceptedResults.Count : 0) +
            " pending=" + _pendingCharacters.Count +
            " targetSpeed=" + CalculateTargetSpeed());
    }

    private bool EnqueueCharacter(int articleIndex)
    {
        if (!_queuedIndices.Add(articleIndex))
        {
            return true;
        }

        if (!currentSentenceController.TryGetCharacter(articleIndex, out RectTransform character) || character == null)
        {
            _queuedIndices.Remove(articleIndex);
            return false;
        }

        CanvasGroup group = character.GetComponent<CanvasGroup>();
        if (group == null)
        {
            group = character.gameObject.AddComponent<CanvasGroup>();
        }

        _pendingCharacters.Enqueue(new PendingCharacter
        {
            articleIndex = articleIndex,
            transform = character,
            canvasGroup = group,
            originalAlpha = group.alpha <= 0f ? 1f : group.alpha
        });
        return true;
    }

    private void EnqueueFollowingNonTypeableCharacters(int articleIndex)
    {
        if (currentSentenceController.ArticleData == null ||
            !currentSentenceController.ArticleData.TryGetSentence(
                currentSentenceController.SentenceIndex,
                out SentenceFocusSentenceRange sentence) || sentence == null)
        {
            return;
        }

        IReadOnlyList<SentenceFocusContentUnit> units = currentSentenceController.ArticleData.ContentUnits;
        for (int i = 0; i < units.Count; i++)
        {
            SentenceFocusContentUnit unit = units[i];
            if (unit == null || unit.articleIndex != articleIndex)
            {
                continue;
            }

            for (int j = i + 1; j < units.Count; j++)
            {
                SentenceFocusContentUnit following = units[j];
                if (following == null || following.articleIndex > sentence.endArticleIndex || following.isTypeable)
                {
                    break;
                }

                if (following.articleIndex < sentence.startArticleIndex)
                {
                    continue;
                }

                if (EnqueueCharacter(following.articleIndex))
                {
                    SentenceFocusDataFlowLogger.LogFlow(
                        "CONVEYOR_ENQUEUE_PUNCTUATION articleIndex=" + following.articleIndex +
                        " after=" + articleIndex);
                }
            }

            return;
        }
    }

    public void RequestSentenceCompletion()
    {
        _sentenceCompleteRequested = true;
    }

    private void UpdatePendingCharacters()
    {
        if (_pendingCharacters.Count == 0 || sentenceViewport == null)
        {
            return;
        }

        float viewportLeft = GetWorldBounds(sentenceViewport).min.x;
        while (_pendingCharacters.Count > 0)
        {
            PendingCharacter item = _pendingCharacters.Peek();
            if (item == null || item.transform == null)
            {
                _pendingCharacters.Dequeue();
                continue;
            }

            Bounds bounds = GetWorldBounds(item.transform);
            float distanceToLeft = bounds.max.x - viewportLeft;
            if (distanceToLeft > fadeStartDistance)
            {
                SetAlpha(item, item.originalAlpha);
            }
            else
            {
                float t = Mathf.InverseLerp(fadeStartDistance, fadeEndDistance, distanceToLeft);
                SetAlpha(item, item.originalAlpha * fadeCurve.Evaluate(Mathf.Clamp01(t)));
            }

            if (bounds.max.x > viewportLeft - fadeEndDistance)
            {
                break;
            }

            SetAlpha(item, 0f);
            item.transform.gameObject.SetActive(false);
            _pendingCharacters.Dequeue();
            _queuedIndices.Remove(item.articleIndex);
            SentenceFocusDataFlowLogger.LogFlow(
                "CONVEYOR_DEQUEUE articleIndex=" + item.articleIndex +
                " pending=" + _pendingCharacters.Count +
                " currentSpeed=" + _currentSpeed);
        }
    }

    private float CalculateTargetSpeed()
    {
        if (_pendingCharacters.Count == 0)
        {
            return 0f;
        }

        if (IsFirstUnverifiedAtOrBeforeViewportLeft())
        {
            return 0f;
        }

        return Mathf.Min(
            maxScrollSpeed,
            baseScrollSpeed + _pendingCharacters.Count * speedPerQueuedCharacter);
    }

    private void HandleSentenceLoaded(int sentenceIndex)
    {
        ClearQueue();
        _verifiedIndices.Clear();
        if (sentenceContent != null)
        {
            sentenceContent.anchoredPosition = Vector2.zero;
        }
    }

    private void ClearQueue()
    {
        while (_pendingCharacters.Count > 0)
        {
            PendingCharacter item = _pendingCharacters.Dequeue();
            if (item != null && item.transform != null)
            {
                SetAlpha(item, item.originalAlpha);
                item.transform.gameObject.SetActive(true);
            }
        }

        _queuedIndices.Clear();
        _currentSpeed = 0f;
        _sentenceCompleteRequested = false;
    }

    private bool IsFirstUnverifiedAtOrBeforeViewportLeft()
    {
        if (currentSentenceController == null || sentenceViewport == null ||
            !TryGetFirstUnverifiedCharacter(out RectTransform character) || character == null)
        {
            return false;
        }

        return GetWorldBounds(character).min.x <= GetWorldBounds(sentenceViewport).min.x + 0.001f;
    }

    private void ClampAtFirstUnverifiedCharacter()
    {
        if (currentSentenceController == null || sentenceViewport == null || sentenceContent == null ||
            !TryGetFirstUnverifiedCharacter(out RectTransform character) || character == null)
        {
            return;
        }

        float viewportLeft = GetWorldBounds(sentenceViewport).min.x;
        float characterLeft = GetWorldBounds(character).min.x;
        float overflow = viewportLeft - characterLeft;
        if (overflow <= 0f)
        {
            return;
        }

        float worldUnitsPerLocalUnit = Mathf.Max(0.0001f, Mathf.Abs(sentenceContent.lossyScale.x));
        sentenceContent.anchoredPosition += Vector2.right * (overflow / worldUnitsPerLocalUnit);
        _currentSpeed = 0f;
        SentenceFocusDataFlowLogger.LogFlow(
            "CONVEYOR_CLAMP firstUnverified=" + character.name +
            " viewportLeft=" + viewportLeft +
            " characterLeft=" + characterLeft +
            " overflow=" + overflow);
    }

    private bool TryGetFirstUnverifiedCharacter(out RectTransform character)
    {
        character = null;
        if (currentSentenceController == null || currentSentenceController.TypeableUnits == null)
        {
            return false;
        }

        IReadOnlyList<SentenceFocusContentUnit> units = currentSentenceController.TypeableUnits;
        for (int i = 0; i < units.Count; i++)
        {
            SentenceFocusContentUnit unit = units[i];
            if (unit != null && !_verifiedIndices.Contains(unit.articleIndex) &&
                currentSentenceController.TryGetCharacter(unit.articleIndex, out character) && character != null)
            {
                return true;
            }
        }

        character = null;
        return false;
    }

    private void ResolveReferences()
    {
        if (currentSentenceController == null)
        {
            currentSentenceController = FindFirstObjectByType<SentenceFocusCurrentSentenceController>();
        }

        if (currentSentenceController != null)
        {
            sentenceContent = currentSentenceController.ConveyorTextContent;
        }

        if (sentenceViewport == null && sentenceContent != null)
        {
            sentenceViewport = sentenceContent.parent as RectTransform;
        }

        // Content 负责移动，Viewport 负责固定裁剪；两者不能是同一个 RectTransform。
        // 如果用户在 Inspector 中误将两者都拖成 Sentence，自动改用 Sentence 的父级。
        if (sentenceContent != null && sentenceViewport == sentenceContent)
        {
            RectTransform parentViewport = sentenceContent.parent as RectTransform;
            if (parentViewport != null)
            {
                sentenceViewport = parentViewport;
                Debug.LogWarning(
                    "SentenceFocusConveyorController：Sentence Content 与 Sentence Viewport 不能是同一个对象，已自动改用 Content 的父级作为 Viewport。",
                    this);
            }
        }
    }

    private void EnsureViewportMask()
    {
        if (!addRectMask2DIfMissing || sentenceViewport == null)
        {
            return;
        }

        if (sentenceViewport.GetComponent<RectMask2D>() == null)
        {
            sentenceViewport.gameObject.AddComponent<RectMask2D>();
        }
    }

    private static void SetAlpha(PendingCharacter item, float alpha)
    {
        if (item != null && item.canvasGroup != null)
        {
            item.canvasGroup.alpha = alpha;
        }
    }

    private static Bounds GetWorldBounds(RectTransform rect)
    {
        Vector3[] corners = new Vector3[4];
        rect.GetWorldCorners(corners);
        Bounds bounds = new Bounds(corners[0], Vector3.zero);
        for (int i = 1; i < corners.Length; i++)
        {
            bounds.Encapsulate(corners[i]);
        }
        return bounds;
    }
}
