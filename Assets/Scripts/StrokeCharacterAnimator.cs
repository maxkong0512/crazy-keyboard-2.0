using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

[RequireComponent(typeof(ArticleDisplaySession))]
public sealed class StrokeCharacterAnimator : MonoBehaviour
{
    [Header("Data")]
    [SerializeField] private StrokeDataRepository repository;
    [SerializeField] private bool hideTextWhileAnimating = true;

    [Header("Animation")]
    [SerializeField, Min(0.01f)] private float durationPerStroke = 0.16f;
    [SerializeField, Min(0f)] private float pauseBetweenStrokes = 0.03f;
    [SerializeField, Min(0.5f)] private float strokeWidth = 5f;
    [SerializeField] private Color strokeColor = Color.green;
    [SerializeField] private bool useUnscaledTime = true;

    private ArticleDisplaySession displaySession;
    private readonly Dictionary<TextMeshProUGUI, Coroutine> animations =
        new Dictionary<TextMeshProUGUI, Coroutine>();
    private readonly Dictionary<TextMeshProUGUI, List<GameObject>> overlays =
        new Dictionary<TextMeshProUGUI, List<GameObject>>();

    private void Awake()
    {
        displaySession = GetComponent<ArticleDisplaySession>();
        if (repository == null) repository = FindFirstObjectByType<StrokeDataRepository>();
    }

    private void OnEnable()
    {
        if (displaySession == null) displaySession = GetComponent<ArticleDisplaySession>();
        if (displaySession != null)
        {
            displaySession.CharacterBecameVerified += OnCharacterBecameVerified;
            displaySession.LayoutWillRebuild += StopAllAnimationsAndClearOverlays;
        }
    }

    private void OnDisable()
    {
        if (displaySession != null)
        {
            displaySession.CharacterBecameVerified -= OnCharacterBecameVerified;
            displaySession.LayoutWillRebuild -= StopAllAnimationsAndClearOverlays;
        }
        StopAllAnimationsAndClearOverlays();
    }

    private void OnCharacterBecameVerified(int articleIndex, TextMeshProUGUI characterView)
    {
        if (repository == null || characterView == null) return;
        repository.LoadCurrentArticleFromSession();
        string value = characterView.text;
        if (!StrokeCharacterDataUtility.TryGetSingleCharacter(value, out char character)) return;

        StrokeCharacterData data;
        if (!repository.TryGet(character, out data) || data.strokes == null || data.strokes.Count == 0) return;

        Coroutine previous;
        if (animations.TryGetValue(characterView, out previous) && previous != null) StopCoroutine(previous);
        ClearOverlay(characterView);
        animations[characterView] = StartCoroutine(PlayCharacter(characterView, data));
    }

    private IEnumerator PlayCharacter(TextMeshProUGUI characterView, StrokeCharacterData data)
    {
        if (hideTextWhileAnimating) characterView.enabled = false;
        List<GameObject> characterOverlays = new List<GameObject>();
        overlays[characterView] = characterOverlays;
        RectTransform targetRect = characterView.rectTransform;
        Rect rect = targetRect.rect;
        float width = Mathf.Max(1f, rect.width);
        float height = Mathf.Max(1f, rect.height);

        for (int strokeIndex = 0; strokeIndex < data.strokes.Count; strokeIndex++)
        {
            StrokePathData stroke = data.strokes[strokeIndex];
            if (stroke == null || stroke.points == null || stroke.points.Count < 2) continue;
            GameObject strokeObject = new GameObject("Stroke_" + strokeIndex);
            strokeObject.transform.SetParent(targetRect, false);
            RectTransform strokeRect = strokeObject.AddComponent<RectTransform>();
            strokeRect.anchorMin = Vector2.zero;
            strokeRect.anchorMax = Vector2.one;
            strokeRect.offsetMin = Vector2.zero;
            strokeRect.offsetMax = Vector2.zero;
            StrokePathGraphic graphic = strokeObject.AddComponent<StrokePathGraphic>();
            graphic.raycastTarget = false;
            graphic.color = strokeColor;
            characterOverlays.Add(strokeObject);

            List<Vector2> normalized = BuildNormalizedPoints(stroke, data.coordinateSize, width, height);
            float elapsed = 0f;
            while (elapsed < durationPerStroke)
            {
                elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
                float progress = Mathf.Clamp01(elapsed / durationPerStroke);
                int pointCount = Mathf.Clamp(Mathf.CeilToInt(progress * normalized.Count), 2, normalized.Count);
                graphic.SetPath(normalized.GetRange(0, pointCount), strokeWidth);
                yield return null;
            }
            graphic.SetPath(normalized, strokeWidth);
            if (pauseBetweenStrokes > 0f)
            {
                if (useUnscaledTime) yield return new WaitForSecondsRealtime(pauseBetweenStrokes);
                else yield return new WaitForSeconds(pauseBetweenStrokes);
            }
        }

        // 动画完成后保留所有已绘制的笔画覆盖层，作为最终书写结果持续显示。
        // hideTextWhileAnimating 为 true 时继续隐藏原 TMP 字符，避免与笔画覆盖层重叠。
        if (!hideTextWhileAnimating && characterView != null)
        {
            characterView.enabled = true;
            Color finalColor = characterView.color;
            finalColor.a = 1f;
            characterView.color = finalColor;
        }
        animations.Remove(characterView);
    }

    private static List<Vector2> BuildNormalizedPoints(
        StrokePathData stroke,
        float coordinateSize,
        float width,
        float height)
    {
        List<Vector2> result = new List<Vector2>(stroke.points.Count);
        for (int i = 0; i < stroke.points.Count; i++)
        {
            Vector2 normalized = StrokeCharacterDataUtility.NormalizePoint(stroke.points[i], coordinateSize);
            result.Add(new Vector2((normalized.x - 0.5f) * width, (0.5f - normalized.y) * height));
        }
        return result;
    }

    private void StopAllAnimationsAndClearOverlays()
    {
        foreach (KeyValuePair<TextMeshProUGUI, Coroutine> pair in animations)
        {
            if (pair.Value != null)
            {
                StopCoroutine(pair.Value);
            }
        }
        animations.Clear();

        foreach (KeyValuePair<TextMeshProUGUI, List<GameObject>> pair in overlays)
        {
            DestroyOverlayObjects(pair.Value);
        }
        overlays.Clear();
    }

    private void ClearOverlay(TextMeshProUGUI characterView)
    {
        List<GameObject> objects;
        if (!overlays.TryGetValue(characterView, out objects)) return;
        DestroyOverlayObjects(objects);
        overlays.Remove(characterView);
    }

    private static void DestroyOverlayObjects(List<GameObject> objects)
    {
        if (objects == null) return;
        for (int i = 0; i < objects.Count; i++)
        {
            if (objects[i] != null) Destroy(objects[i]);
        }
        objects.Clear();
    }
}
