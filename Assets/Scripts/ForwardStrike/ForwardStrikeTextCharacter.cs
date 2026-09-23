using System.Collections;
using TMPro;
using UnityEngine;

public sealed class ForwardStrikeTextCharacter : MonoBehaviour
{
    [SerializeField] private TMP_Text textView;
    [SerializeField, Min(0f)] private float fadeDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float failurePulseDuration = 0.16f;
    [SerializeField, Min(1f)] private float failurePulseScale = 1.18f;

    private CanvasGroup canvasGroup;
    private Vector3 originalScale;
    private Coroutine visualRoutine;

    public int ArticleIndex { get; private set; } = -1;
    public bool IsTypeable { get; private set; }
    public bool IsHidden { get; private set; }
    public string Text => textView == null ? string.Empty : textView.text;

    public void Initialize(string character, int articleIndex, bool isTypeable)
    {
        textView = textView == null ? GetComponent<TMP_Text>() : textView;
        if (textView != null)
        {
            textView.text = character ?? string.Empty;
        }

        ArticleIndex = articleIndex;
        IsTypeable = isTypeable;
        IsHidden = false;
        originalScale = transform.localScale;
        canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = gameObject.AddComponent<CanvasGroup>();
        }
        canvasGroup.alpha = 1f;
        gameObject.SetActive(true);
    }

    public void FadeOut()
    {
        if (IsHidden)
        {
            return;
        }
        StopVisualRoutine();
        visualRoutine = StartCoroutine(FadeRoutine());
    }

    public void PulseFailure()
    {
        if (IsHidden)
        {
            return;
        }
        StopVisualRoutine();
        visualRoutine = StartCoroutine(PulseRoutine());
    }

    private IEnumerator FadeRoutine()
    {
        float duration = Mathf.Max(0f, fadeDuration);
        float start = canvasGroup == null ? 1f : canvasGroup.alpha;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            if (canvasGroup != null)
            {
                canvasGroup.alpha = Mathf.Lerp(start, 0f, duration <= 0f ? 1f : elapsed / duration);
            }
            yield return null;
        }
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
        }
        IsHidden = true;
        gameObject.SetActive(false);
    }

    private IEnumerator PulseRoutine()
    {
        float half = Mathf.Max(0.005f, failurePulseDuration * 0.5f);
        Vector3 enlarged = originalScale * Mathf.Max(1f, failurePulseScale);
        float elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            transform.localScale = Vector3.Lerp(originalScale, enlarged, elapsed / half);
            yield return null;
        }
        elapsed = 0f;
        while (elapsed < half)
        {
            elapsed += Time.deltaTime;
            transform.localScale = Vector3.Lerp(enlarged, originalScale, elapsed / half);
            yield return null;
        }
        transform.localScale = originalScale;
    }

    private void StopVisualRoutine()
    {
        if (visualRoutine != null)
        {
            StopCoroutine(visualRoutine);
            visualRoutine = null;
        }
        if (!IsHidden && originalScale != Vector3.zero)
        {
            transform.localScale = originalScale;
        }
    }
}
