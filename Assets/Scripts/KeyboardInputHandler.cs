using System;
using System.Text;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>
/// 可在 Inspector 中绑定的字符串事件。
/// 输入显示组件可订阅 onPinyinChanged；练习控制器可订阅 onSubmitRequested。
/// </summary>
[Serializable]
public sealed class StringInputEvent : UnityEvent<string>
{
}

/// <summary>
/// 物理键盘输入边界。
/// 
/// 该组件只读取 A-Z、维护本次提交前的拼音缓冲，并把同一份缓冲通知给验证端和显示端。
/// 它不调用 JudgeEngine、不处理文章、标点目标、进度、UI 文字对象、语音或事件总线。
/// JudgeEngine 的调用应由练习流程控制器在收到 onSubmitRequested 后完成。
/// </summary>
public sealed class KeyboardInputHandler : MonoBehaviour
{
    private static readonly Key[] LetterKeys =
    {
        Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J,
        Key.K, Key.L, Key.M, Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T,
        Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z
    };

    [SerializeField]
    [Tooltip("关闭后，本组件不再读取任何物理键盘输入；当前缓冲不会被自动清空。")]
    private bool inputEnabled = true;

    [SerializeField]
    [Tooltip("缓冲区每次变化时触发。将其绑定至输入显示组件和/或 Judge 预计算接收端。")]
    private StringInputEvent onPinyinChanged = new StringInputEvent();

    [SerializeField]
    [Tooltip("仅按下空格键时触发。该事件不会清空缓冲，由练习流程在完成判定后调用 ClearInput；主 Enter 与小键盘 Enter 保留给 GameplayController。")]
    private StringInputEvent onSubmitRequested = new StringInputEvent();

    private readonly StringBuilder _pinyinBuffer = new StringBuilder();

    /// <summary>当前未提交的、只含小写 a-z 的拼音缓冲。</summary>
    public string CurrentPinyin
    {
        get { return _pinyinBuffer.ToString(); }
    }

    /// <summary>是否接受键盘输入。</summary>
    public bool InputEnabled
    {
        get { return inputEnabled; }
    }

    /// <summary>
    /// 代码订阅接口。与 Inspector 中的 UnityEvent 同时触发，二者接收到完全一致的 CurrentPinyin。
    /// </summary>
    public event Action<string> PinyinChanged;

    /// <summary>
    /// 提交请求接口。订阅者通常读取该参数后调用 JudgeEngine.ValidateBatch，再根据结果决定是否 ClearInput。
    /// </summary>
    public event Action<string> SubmitRequested;

    /// <summary>字母、Space、Backspace 发生时触发，用于让文章显示立即回到当前打字位置。</summary>
    public event Action InputActivity;

    private void Update()
    {
        if (!inputEnabled)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        // Ctrl/Command 快捷键（尤其 Ctrl/Cmd+V）不应把字母写入拼音缓冲。
        if (HasShortcutModifier(keyboard))
        {
            return;
        }

        if (keyboard.backspaceKey.wasPressedThisFrame)
        {
            Backspace();
            return;
        }

        // Enter 与小键盘 Enter 由 GameplayController 用于打开/关闭 Gameplay 菜单；此处只处理空格提交。
        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            RequestSubmit();
            return;
        }

        for (int i = 0; i < LetterKeys.Length; i++)
        {
            if (keyboard[LetterKeys[i]].wasPressedThisFrame)
            {
                AppendPhysicalLetter((char)('a' + i));
                return;
            }
        }

        // 未被上述分支处理的按键（标点、数字、IME 合成文本、功能键）一律静默忽略。
    }

    /// <summary>
    /// 手动追加一个物理字母。非 ASCII A-Z 不写入缓冲，并返回 false。
    /// 该公开方法便于自动化测试或自定义硬件输入适配器复用同一套过滤规则。
    /// </summary>
    public bool AppendPhysicalLetter(char key)
    {
        char lowerCase = char.ToLowerInvariant(key);
        if (lowerCase < 'a' || lowerCase > 'z')
        {
            return false;
        }

        _pinyinBuffer.Append(lowerCase);
        NotifyInputActivity();
        NotifyPinyinChanged();
        return true;
    }

    /// <summary>删除最后一个有效字母。缓冲为空时不广播变化，并返回 false。</summary>
    public bool Backspace()
    {
        if (_pinyinBuffer.Length == 0)
        {
            return false;
        }

        _pinyinBuffer.Length -= 1;
        NotifyInputActivity();
        NotifyPinyinChanged();
        return true;
    }

    /// <summary>
    /// 向练习流程发出提交请求。空缓冲不触发，以避免创建无意义的空批次。
    /// 本方法故意不调用 JudgeEngine，也不清空输入；调用方应在消费结果后显式调用 ClearInput。
    /// </summary>
    public void RequestSubmit()
    {
        if (_pinyinBuffer.Length == 0)
        {
            return;
        }

        string submittedPinyin = CurrentPinyin;
        NotifyInputActivity();
        if (SubmitRequested != null)
        {
            SubmitRequested(submittedPinyin);
        }

        onSubmitRequested.Invoke(submittedPinyin);
    }

    /// <summary>清空缓冲，并通知 Judge 预计算接收端与显示端将内容同步为空字符串。</summary>
    public void ClearInput()
    {
        if (_pinyinBuffer.Length == 0)
        {
            return;
        }

        _pinyinBuffer.Length = 0;
        NotifyPinyinChanged();
    }

    /// <summary>由暂停界面、文章切换或焦点管理系统控制是否接收键盘输入。</summary>
    public void SetInputEnabled(bool enabled)
    {
        inputEnabled = enabled;
    }

    private void NotifyInputActivity()
    {
        if (InputActivity != null)
        {
            InputActivity();
        }
    }

    private void NotifyPinyinChanged()
    {
        string currentPinyin = CurrentPinyin;
        if (PinyinChanged != null)
        {
            PinyinChanged(currentPinyin);
        }

        onPinyinChanged.Invoke(currentPinyin);
    }

    private static bool HasShortcutModifier(Keyboard keyboard)
    {
        return keyboard.ctrlKey.isPressed ||
               keyboard.leftMetaKey.isPressed ||
               keyboard.rightMetaKey.isPressed;
    }
}
