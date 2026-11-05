using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 单个 TMP_InputField 的浮动标签控制器。
/// 输入框获得焦点或存在内容时，标签上浮并缩小；失去焦点且为空时，标签回到原位。
/// 不修改输入内容、密码类型、提交逻辑或导航逻辑。
/// </summary>
public sealed class ForwardStrikeFloatingLabelInput : MonoBehaviour
{
    [Header("引用")]
    [SerializeField] private TMP_InputField inputField;
    [SerializeField] private RectTransform floatingLabel;
    [SerializeField] private TMP_Text placeholder;

    [Header("浮动位置")]
    [Tooltip("标签正常状态相对于当前初始位置的偏移。通常保持 0。")]
    [SerializeField] private Vector2 restingOffset = Vector2.zero;
    [Tooltip("标签浮动状态相对于当前初始位置的偏移。Y 为正表示向上。")]
    [SerializeField] private Vector2 floatingOffset = new Vector2(0f, 28f);

    [Header("浮动大小")]
    [SerializeField] private Vector3 restingScale = Vector3.one;
    [SerializeField] private Vector3 floatingScale = new Vector3(0.78f, 0.78f, 0.78f);

    [Header("动画")]
    [Min(0f)]
    [SerializeField] private float animationDuration = 0.16f;
    [SerializeField] private AnimationCurve animationCurve = null;
    [SerializeField] private bool hidePlaceholderWhenFloating = true;

    [Header("颜色（可选）")]
    [SerializeField] private bool changeLabelColor = false;
    [SerializeField] private Color restingColor = Color.white;
    [SerializeField] private Color floatingColor = Color.white;

    private Vector2 initialAnchoredPosition;
    private Coroutine animationRoutine;
    private bool isFloating;
    private bool initialized;

    private void Reset()
    {
        inputField = GetComponent<TMP_InputField>();
        if (inputField != null && placeholder == null)
            placeholder = inputField.placeholder as TMP_Text;
    }

    private void Awake()
    {
        if (inputField == null) inputField = GetComponent<TMP_InputField>();
        if (inputField == null)
        {
            Debug.LogWarning("[FloatingLabel] 未找到 TMP_InputField。", this);
            return;
        }

        if (floatingLabel == null)
            Debug.LogWarning("[FloatingLabel] Floating Label 未绑定。", this);

        if (placeholder == null)
            placeholder = inputField.placeholder as TMP_Text;

        if (floatingLabel != null)
        {
            initialAnchoredPosition = floatingLabel.anchoredPosition;
            floatingLabel.anchoredPosition = initialAnchoredPosition + restingOffset;
            floatingLabel.localScale = restingScale;
        }

        if (changeLabelColor && floatingLabel != null)
        {
            TMP_Text labelText = floatingLabel.GetComponent<TMP_Text>();
            if (labelText != null) labelText.color = restingColor;
        }

        initialized = true;
    }

    private void OnEnable()
    {
        if (inputField == null) inputField = GetComponent<TMP_InputField>();
        if (inputField == null) return;
        inputField.onSelect.AddListener(HandleSelected);
        inputField.onDeselect.AddListener(HandleDeselected);
        inputField.onValueChanged.AddListener(HandleValueChanged);
        RefreshImmediate();
    }

    private void OnDisable()
    {
        if (inputField == null) return;
        inputField.onSelect.RemoveListener(HandleSelected);
        inputField.onDeselect.RemoveListener(HandleDeselected);
        inputField.onValueChanged.RemoveListener(HandleValueChanged);
    }

    private void HandleSelected(string _) => SetFloating(true, true);

    private void HandleDeselected(string _)
    {
        SetFloating(!string.IsNullOrEmpty(inputField == null ? string.Empty : inputField.text), true);
    }

    private void HandleValueChanged(string value)
    {
        if (inputField != null && inputField.isFocused)
            SetFloating(true, true);
        else
            SetFloating(!string.IsNullOrEmpty(value), true);
    }

    public void RefreshImmediate()
    {
        if (!initialized || inputField == null) return;
        bool shouldFloat = inputField.isFocused || !string.IsNullOrEmpty(inputField.text);
        SetFloating(shouldFloat, false);
    }

    private void SetFloating(bool value, bool animate)
    {
        isFloating = value;
        if (animationRoutine != null) StopCoroutine(animationRoutine);
        if (!animate || animationDuration <= 0f || floatingLabel == null)
        {
            ApplyVisual(value ? 1f : 0f);
            return;
        }
        animationRoutine = StartCoroutine(AnimateVisual(value));
    }

    private IEnumerator AnimateVisual(bool targetFloating)
    {
        float start = isFloating == targetFloating ? 0f : 1f;
        float elapsed = 0f;
        bool fromFloating = !targetFloating;
        while (elapsed < animationDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / animationDuration);
            float eased = animationCurve == null ? Mathf.SmoothStep(0f, 1f, t) : animationCurve.Evaluate(t);
            ApplyVisual(targetFloating ? eased : 1f - eased);
            yield return null;
        }
        ApplyVisual(targetFloating ? 1f : 0f);
        animationRoutine = null;
    }

    private void ApplyVisual(float amount)
    {
        if (floatingLabel != null)
        {
            floatingLabel.anchoredPosition = initialAnchoredPosition + Vector2.Lerp(restingOffset, floatingOffset, amount);
            floatingLabel.localScale = Vector3.Lerp(restingScale, floatingScale, amount);
            if (changeLabelColor)
            {
                TMP_Text labelText = floatingLabel.GetComponent<TMP_Text>();
                if (labelText != null) labelText.color = Color.Lerp(restingColor, floatingColor, amount);
            }
        }

        if (placeholder != null && hidePlaceholderWhenFloating)
            placeholder.gameObject.SetActive(amount < 0.5f);
    }
}
