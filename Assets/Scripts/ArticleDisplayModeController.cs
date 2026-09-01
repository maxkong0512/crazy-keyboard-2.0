using System;
using UnityEngine;
using UnityEngine.Events;

public enum ArticleDisplayMode
{
    VerifiedOnly = 0,
    SentencePreview = 1
}

[Serializable]
public sealed class ArticleDisplayModeChangedEvent : UnityEvent<string>
{
}

/// <summary>
/// 管理正文显示方式。它不负责输入或拼音验证；切换模式时要求 PracticeController 从当前文章开头重新开始。
/// </summary>
public sealed class ArticleDisplayModeController : MonoBehaviour
{
    [Header("模式连接")]
    [SerializeField]
    [Tooltip("负责重置当前文章进度并按新显示模式重新加载。")]
    private PracticeController practiceController;

    [SerializeField]
    private ArticleDisplayMode defaultMode = ArticleDisplayMode.SentencePreview;

    [Header("事件")]
    [SerializeField]
    private ArticleDisplayModeChangedEvent onDisplayModeChanged = new ArticleDisplayModeChangedEvent();

    private ArticleDisplayMode _currentMode;

    public ArticleDisplayMode CurrentMode { get { return _currentMode; } }
    public string CurrentModeId { get { return ToModeId(_currentMode); } }
    public ArticleDisplayModeChangedEvent OnDisplayModeChanged { get { return onDisplayModeChanged; } }

    private void Awake()
    {
        _currentMode = defaultMode;
    }

    private void Start()
    {
        // PracticeController 可能先于本控制器完成 OnEnable/Start，
        // 因此进入打字页面后再同步一次，确保实际显示模式与默认模式一致。
        if (practiceController != null)
        {
            practiceController.SetDisplayModeAndRestart(_currentMode);
        }
    }

    public void ToggleDisplayMode()
    {
        SetDisplayMode(_currentMode == ArticleDisplayMode.VerifiedOnly
            ? ArticleDisplayMode.SentencePreview
            : ArticleDisplayMode.VerifiedOnly);
    }

    public void SetDisplayMode(ArticleDisplayMode mode)
    {
        if (!Enum.IsDefined(typeof(ArticleDisplayMode), mode))
        {
            mode = ArticleDisplayMode.VerifiedOnly;
        }

        _currentMode = mode;
        if (practiceController != null)
        {
            practiceController.SetDisplayModeAndRestart(mode);
        }

        if (onDisplayModeChanged != null)
        {
            onDisplayModeChanged.Invoke(CurrentModeId);
        }
    }

    public void SetDisplayModeById(string modeId)
    {
        SetDisplayMode(string.Equals(modeId, "sentence_preview", StringComparison.OrdinalIgnoreCase)
            ? ArticleDisplayMode.SentencePreview
            : ArticleDisplayMode.VerifiedOnly);
    }

    public void SelectNextDisplayMode()
    {
        ToggleDisplayMode();
    }

    public static string ToModeId(ArticleDisplayMode mode)
    {
        return mode == ArticleDisplayMode.SentencePreview ? "sentence_preview" : "verified_only";
    }
}
