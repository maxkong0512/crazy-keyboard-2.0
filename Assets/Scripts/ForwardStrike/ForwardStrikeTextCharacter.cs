using System.Collections;
using TMPro;
using UnityEngine;

public sealed class ForwardStrikeTextCharacter : MonoBehaviour
{
    [SerializeField] private TMP_Text textView;
    [SerializeField, Min(0f)] private float fadeDuration = 0.2f;
    [SerializeField, Min(0.01f)] private float failurePulseDuration = 0.16f;
    [SerializeField, Min(1f)] private float failurePulseScale = 1.18f;
    [SerializeField, Min(0.01f)] private float impactPulseCycleDuration = 0.16f;

    private CanvasGroup canvasGroup;
    private Vector3 originalScale;
    private Coroutine visualRoutine;
    private bool isFadingOut;
    private bool impactHeld;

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
        isFadingOut = false;
        impactHeld = false;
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
        if (IsHidden || isFadingOut)
        {
            return;
        }
        isFadingOut = true;
        StopVisualRoutine();
        visualRoutine = StartCoroutine(FadeRoutine());
    }

    public void PulseFailure()
    {
        if (IsHidden || isFadingOut)
        {
            return;
        }
        impactHeld = false;
        StopVisualRoutine();
        visualRoutine = StartCoroutine(PulseRoutine());
    }

    public void BeginImpactHold(float scale)
    {
        if (IsHidden || isFadingOut)
        {
            return;
        }

        impactHeld = true;
        StopVisualRoutine();
        visualRoutine = StartCoroutine(ImpactPulseRoutine(scale));
    }

    public void EndImpactHold()
    {
        if (!impactHeld)
        {
            return;
        }

        impactHeld = false;
        StopVisualRoutine();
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
        yield return PulseRoutine(failurePulseDuration, failurePulseScale);
    }

    private IEnumerator ImpactPulseRoutine(float scale)
    {
        while (impactHeld && !IsHidden && !isFadingOut)
        {
            yield return PulseRoutine(impactPulseCycleDuration, scale);
        }

        if (!IsHidden)
        {
            transform.localScale = originalScale;
        }
        visualRoutine = null;
    }

    private IEnumerator PulseRoutine(float duration, float scale)
    {
        float half = Mathf.Max(0.005f, duration * 0.5f);
        Vector3 enlarged = originalScale * Mathf.Max(1f, scale);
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
