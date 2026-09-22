using TMPro;
using UnityEngine;

/// <summary>
/// 显示 SentenceFocusInputController 当前正在输入的拼音字母。
/// 输入字母时实时更新；按 Space 提交后由输入控制器清空缓冲，本组件同步清空显示。
/// </summary>
public sealed class SentenceFocusCurrentInputDisplay : MonoBehaviour
{
    [SerializeField] private SentenceFocusInputController inputController;
    [SerializeField] private TMP_Text displayText;
    [SerializeField] private bool hideWhenEmpty = true;
    [SerializeField] private string emptyText = "";

    private string _lastDisplayedValue;

    private void Awake()
    {
        ResolveReferences();
        RefreshDisplay(true);
    }

    private void LateUpdate()
    {
        RefreshDisplay(false);
    }

    private void OnDisable()
    {
        if (displayText != null && hideWhenEmpty)
        {
            displayText.text = emptyText;
        }
    }

    private void ResolveReferences()
    {
        if (inputController == null)
        {
            inputController = FindFirstObjectByType<SentenceFocusInputController>();
        }

        if (displayText == null)
        {
            displayText = GetComponent<TMP_Text>();
        }
    }

    private void RefreshDisplay(bool force)
    {
        if (displayText == null)
        {
            return;
        }

        string currentValue = inputController != null ? inputController.CurrentInput : string.Empty;
        string nextText = string.IsNullOrEmpty(currentValue) && hideWhenEmpty
            ? emptyText
            : currentValue;

        if (!force && nextText == _lastDisplayedValue)
        {
            return;
        }

        displayText.text = nextText;
        _lastDisplayedValue = nextText;
    }
}
