using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;

/// <summary>
/// ControlPanel 按钮的轻量点击反馈。
/// 鼠标按下由 PointerDown 触发，Enter 激活由 GameplayController 调用 PlayPressedEffect。
/// 使用非缩放时间，确保暂停面板打开且 Time.timeScale 为 0 时仍然可见。
/// </summary>
public sealed class ForwardStrikeButtonPressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
{
    [Header("缩放反馈")]
    [SerializeField, Range(0.8f, 1f)] private float pressedScale = 0.95f;
    [SerializeField, Min(0f)] private float pressDuration = 0.06f;
    [SerializeField, Min(0f)] private float releaseDuration = 0.1f;

    private Vector3 normalScale;
    private Coroutine feedbackRoutine;
    private bool initialized;

    private void Awake()
    {
        Initialize();
    }

    public void Initialize()
    {
        if (initialized)
        {
            return;
        }

        normalScale = transform.localScale;
        initialized = true;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        PlayPressedEffect();
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        ReleasePressedEffect();
    }

    public void PlayPressedEffect()
    {
        Initialize();
        StartFeedbackRoutine(pressedScale, pressDuration, normalScale, releaseDuration);
    }

    public void ReleasePressedEffect()
    {
        Initialize();
        StartFeedbackRoutine(1f, releaseDuration, normalScale, releaseDuration);
    }

    private void StartFeedbackRoutine(float targetMultiplier, float firstDuration, Vector3 finalScale, float finalDuration)
    {
        if (feedbackRoutine != null)
        {
            StopCoroutine(feedbackRoutine);
        }

        feedbackRoutine = StartCoroutine(PlayFeedbackRoutine(targetMultiplier, firstDuration, finalScale, finalDuration));
    }

    private IEnumerator PlayFeedbackRoutine(float targetMultiplier, float firstDuration, Vector3 finalScale, float finalDuration)
    {
        Vector3 targetScale = normalScale * targetMultiplier;
        yield return ScaleTo(targetScale, firstDuration);
        yield return ScaleTo(finalScale, finalDuration);
        transform.localScale = finalScale;
        feedbackRoutine = null;
    }

    private IEnumerator ScaleTo(Vector3 target, float duration)
    {
        Vector3 start = transform.localScale;
        if (duration <= 0f)
        {
            transform.localScale = target;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.unscaledDeltaTime;
            transform.localScale = Vector3.Lerp(start, target, Mathf.Clamp01(elapsed / duration));
            yield return null;
        }

        transform.localScale = target;
    }
}
