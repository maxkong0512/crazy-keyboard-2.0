using System;
using TMPro;
using UnityEngine;

/// <summary>
/// 当前拼音输入缓冲的显示端。
/// 
/// 本组件不直接监听物理键盘、不读取主题、不处理正文布局，也不调用 JudgeEngine。
/// 它只订阅 KeyboardInputHandler.PinyinChanged，将同一份拼音缓冲显示到 TMP 文本区域。
/// 空格提交后的清空仍由练习流程调用 KeyboardInputHandler.ClearInput；本组件收到空字符串后自动清空显示。
/// </summary>
public sealed class InputDisplaySession : MonoBehaviour
{
    [SerializeField]
    [Tooltip("唯一的拼音输入来源。请绑定同一打字页面上的 KeyboardInputHandler。")]
    private KeyboardInputHandler keyboardInputHandler;

    [SerializeField]
    [Tooltip("显示当前输入拼音的 TextMeshProUGUI / TMP Text 组件。字体、字号、对齐与位置直接在该组件的 Inspector 中设置。")]
    private TMP_Text inputTextDisplay;

    private KeyboardInputHandler _subscribedInputHandler;

    /// <summary>当前实际显示的拼音；显示组件未绑定时返回空字符串。</summary>
    public string DisplayedPinyin
    {
        get { return inputTextDisplay == null ? string.Empty : inputTextDisplay.text ?? string.Empty; }
    }

    /// <summary>显示文字改变时触发，参数为当前完整拼音内容。</summary>
    public event Action<string> DisplayedPinyinChanged;

    private void OnEnable()
    {
        SubscribeToInputHandler();
        RefreshFromInputHandler();
    }

    private void OnDisable()
    {
        UnsubscribeFromInputHandler();
    }

    /// <summary>从已绑定的 KeyboardInputHandler 读取 CurrentPinyin 并刷新显示。</summary>
    public void RefreshFromInputHandler()
    {
        SetDisplayedPinyin(keyboardInputHandler == null ? string.Empty : keyboardInputHandler.CurrentPinyin);
    }

    /// <summary>
    /// 设置显示文本。此方法不会回写 KeyboardInputHandler，仅供事件回调、场景预览或 UI 调试使用。
    /// 正常运行时应由 PinyinChanged 事件驱动。
    /// </summary>
    public void SetDisplayedPinyin(string pinyin)
    {
        string safePinyin = pinyin ?? string.Empty;
        if (inputTextDisplay == null || inputTextDisplay.text == safePinyin)
        {
            return;
        }

        inputTextDisplay.text = safePinyin;
        if (DisplayedPinyinChanged != null)
        {
            DisplayedPinyinChanged(safePinyin);
        }
    }

    /// <summary>
    /// 清空显示区域。正常提交完成时无需直接调用；KeyboardInputHandler.ClearInput 的同步事件会自动完成此操作。
    /// </summary>
    public void ClearDisplay()
    {
        SetDisplayedPinyin(string.Empty);
    }

    private void SubscribeToInputHandler()
    {
        if (keyboardInputHandler == _subscribedInputHandler)
        {
            return;
        }

        UnsubscribeFromInputHandler();
        _subscribedInputHandler = keyboardInputHandler;
        if (_subscribedInputHandler != null)
        {
            _subscribedInputHandler.PinyinChanged += HandlePinyinChanged;
        }
    }

    private void UnsubscribeFromInputHandler()
    {
        if (_subscribedInputHandler != null)
        {
            _subscribedInputHandler.PinyinChanged -= HandlePinyinChanged;
            _subscribedInputHandler = null;
        }
    }

    private void HandlePinyinChanged(string currentPinyin)
    {
        SetDisplayedPinyin(currentPinyin);
    }
}
