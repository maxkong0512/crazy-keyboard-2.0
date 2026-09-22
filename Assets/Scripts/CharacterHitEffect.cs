using System.Collections;
using TMPro;
using UnityEngine;

/// <summary>
/// 单个字符的原型击打反馈。
/// 第一阶段使用缩放、震动、颜色和淡出，不涉及物理碎片或 Mesh 切割。
/// </summary>
[DisallowMultipleComponent]
public sealed class CharacterHitEffect : MonoBehaviour
{
    [Header("显示引用")]
    [SerializeField] private TMP_Text textView;
    [SerializeField] private RectTransform visualRectTransform;

    [Header("效果参数")]
    [SerializeField, Min(0.01f)] private float hitDuration = 0.28f;
    [SerializeField, Min(0f)] private float shakeDistance = 8f;
    [SerializeField, Min(0.01f)] private float hitScale = 1.12f;
    [SerializeField] private Color hitColor = new Color(1f, 0.35f, 0.2f, 1f);
    [SerializeField] private bool hideOnComplete = true;

    private Coroutine _effectCoroutine;
    private Vector3 _originalLocalPosition;
    private Vector3 _originalLocalScale;
    private Color _originalColor = Color.white;

    private void Awake()
    {
        if (visualRectTransform == null)
        {
            visualRectTransform = transform as RectTransform;
        }

        if (textView == null)
        {
            textView = GetComponent<TMP_Text>();
        }

        if (visualRectTransform != null)
        {
            _originalLocalPosition = visualRectTransform.localPosition;
            _originalLocalScale = visualRectTransform.localScale;
        }

        if (textView != null)
        {
            _originalColor = textView.color;
        }
    }

    [ContextMenu("测试击打效果")]
    public void TestHit()
    {
        PlayHit();
    }

    [ContextMenu("恢复字符显示")]
    public void ResetVisual()
    {
        if (_effectCoroutine != null)
        {
            StopCoroutine(_effectCoroutine);
            _effectCoroutine = null;
        }

        if (visualRectTransform != null)
        {
            visualRectTransform.localPosition = _originalLocalPosition;
            visualRectTransform.localScale = _originalLocalScale;
        }

        if (textView != null)
        {
            textView.color = _originalColor;
        }

        gameObject.SetActive(true);
    }

    public void PlayHit()
    {
        if (_effectCoroutine != null)
        {
            StopCoroutine(_effectCoroutine);
        }

        gameObject.SetActive(true);
        _effectCoroutine = StartCoroutine(HitRoutine());
    }

    private IEnumerator HitRoutine()
    {
        if (visualRectTransform == null || textView == null)
        {
            yield break;
        }

        float elapsed = 0f;
        Color targetColor = hitColor;
        targetColor.a = _originalColor.a;

        while (elapsed < hitDuration)
        {
            elapsed += Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / hitDuration);

            float impact = Mathf.Clamp01(normalized / 0.25f);
            float recover = Mathf.Clamp01((normalized - 0.25f) / 0.75f);
            float scaleFactor = Mathf.Lerp(hitScale, 1f, recover);
            float shake = Mathf.Sin(normalized * Mathf.PI * 10f) * shakeDistance * (1f - normalized);

            visualRectTransform.localScale = _originalLocalScale * scaleFactor;
            visualRectTransform.localPosition = _originalLocalPosition + new Vector3(shake, 0f, 0f);
            textView.color = Color.Lerp(_originalColor, targetColor, impact);

            if (hideOnComplete)
            {
                Color fadeColor = textView.color;
                fadeColor.a = Mathf.Lerp(_originalColor.a, 0f, normalized);
                textView.color = fadeColor;
            }

            yield return null;
        }

        visualRectTransform.localPosition = _originalLocalPosition;
        visualRectTransform.localScale = _originalLocalScale;

        if (hideOnComplete)
        {
            gameObject.SetActive(false);
        }
        else
        {
            textView.color = _originalColor;
        }

        _effectCoroutine = null;
    }
}
