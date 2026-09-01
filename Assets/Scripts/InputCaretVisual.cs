using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 输入区域下横线光标的纯表现组件。
/// 
/// 本组件只负责显示、隐藏、定位、着色与闪烁；不读取键盘、不判断输入内容，也不访问主题目录。
/// InputDisplaySession 在文字或主题改变后调用 SetCaretState 更新本组件。
/// </summary>
public sealed class InputCaretVisual : MonoBehaviour
{
    [SerializeField]
    [Tooltip("用于呈现下横线光标的 Image。若留空，启动时自动读取当前对象上的 Image。")]
    private Image caretImage;

    [SerializeField]
    [Min(0f)]
    [Tooltip("光标可见与隐藏各持续的秒数。设为 0 时光标常亮。")]
    private float blinkInterval = 0.55f;

    [SerializeField]
    [Tooltip("光标开始显示后，是否自动闪烁。")]
    private bool blinkEnabled = true;

    private RectTransform _caretRectTransform;
    private bool _shouldBeVisible = true;
    private bool _blinkState = true;
    private float _nextBlinkTime;

    /// <summary>下横线的实际宽度；未配置 RectTransform 时返回 0。</summary>
    public float Width
    {
        get
        {
            RectTransform rectTransform = CaretRectTransform;
            return rectTransform == null ? 0f : rectTransform.rect.width;
        }
    }

    /// <summary>下横线的实际高度；未配置 RectTransform 时返回 0。</summary>
    public float Height
    {
        get
        {
            RectTransform rectTransform = CaretRectTransform;
            return rectTransform == null ? 0f : rectTransform.rect.height;
        }
    }

    private void Awake()
    {
        EnsureImage();
        ApplyVisibility();
    }

    private void OnEnable()
    {
        ResetBlink();
    }

    private void Update()
    {
        if (!_shouldBeVisible || !blinkEnabled || blinkInterval <= 0f)
        {
            return;
        }

        if (Time.unscaledTime < _nextBlinkTime)
        {
            return;
        }

        _blinkState = !_blinkState;
        _nextBlinkTime = Time.unscaledTime + blinkInterval;
        ApplyVisibility();
    }

    /// <summary>
    /// 更新光标的父对象局部坐标、颜色和显示状态。调用后光标会立即显示并重新开始闪烁计时。
    /// </summary>
    public void SetCaretState(Vector2 localPosition, Color color, bool visible)
    {
        EnsureImage();
        RectTransform rectTransform = CaretRectTransform;
        if (rectTransform != null)
        {
            rectTransform.anchoredPosition = localPosition;
        }

        if (caretImage != null)
        {
            caretImage.color = color;
        }

        _shouldBeVisible = visible;
        ResetBlink();
    }

    /// <summary>设置光标是否处于可显示状态；隐藏不会改变已记录的位置或颜色。</summary>
    public void SetVisible(bool visible)
    {
        _shouldBeVisible = visible;
        ResetBlink();
    }

    /// <summary>单独更新下横线颜色。</summary>
    public void SetColor(Color color)
    {
        EnsureImage();
        if (caretImage != null)
        {
            caretImage.color = color;
        }
    }

    /// <summary>单独更新下横线位置；坐标相对于 Caret 的父对象。</summary>
    public void SetLocalPosition(Vector2 localPosition)
    {
        RectTransform rectTransform = CaretRectTransform;
        if (rectTransform != null)
        {
            rectTransform.anchoredPosition = localPosition;
        }
    }

    private RectTransform CaretRectTransform
    {
        get
        {
            if (_caretRectTransform == null)
            {
                _caretRectTransform = transform as RectTransform;
            }

            return _caretRectTransform;
        }
    }

    private void EnsureImage()
    {
        if (caretImage == null)
        {
            caretImage = GetComponent<Image>();
        }
    }

    private void ResetBlink()
    {
        _blinkState = true;
        _nextBlinkTime = Time.unscaledTime + blinkInterval;
        ApplyVisibility();
    }

    private void ApplyVisibility()
    {
        EnsureImage();
        if (caretImage != null)
        {
            caretImage.enabled = _shouldBeVisible && (!blinkEnabled || blinkInterval <= 0f || _blinkState);
        }
    }
}
