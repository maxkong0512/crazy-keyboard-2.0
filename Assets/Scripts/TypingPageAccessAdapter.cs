using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.UI;

/// <summary>
/// 打字页面的 AccessGate 适配层。
/// 当前不负责联网或登录，只提供统一的允许/锁定入口，供开发测试和未来 AccessGate 调用。
/// </summary>
public sealed class TypingPageAccessAdapter : MonoBehaviour
{
    [Header("开发测试")]
    [SerializeField]
    [Tooltip("开发阶段启动时是否允许使用打字页面。联网登录功能完成前建议保持勾选。")]
    private bool startWithAccessGranted = true;

    [Header("受控脚本")]
    [SerializeField] private KeyboardInputHandler keyboardInputHandler;
    [SerializeField] private GameplayController gameplayController;

    [Header("受控 UI")]
    [SerializeField]
    [Tooltip("将需要在未授权时禁用的 Button、Scrollbar 或其他 Selectable 拖入此列表。")]
    private Selectable[] interactiveControls = new Selectable[0];

    [Header("可选锁定提示")]
    [SerializeField] private GameObject accessLockedNotice;
    [SerializeField] private AccessGrantedChangedEvent accessGrantedChanged = new AccessGrantedChangedEvent();

    private bool[] _originalInteractableStates = new bool[0];
    private bool _accessGranted;

    public bool IsAccessGranted { get { return _accessGranted; } }
    public event Action<bool> AccessGrantedChanged;

    private void Awake()
    {
        CacheOriginalInteractableStates();
        SetAccessGranted(startWithAccessGranted, true);
    }

    /// <summary>未来由真正的联网登录 AccessGate 调用；true 解锁，false 锁定。</summary>
    public void SetAccessGranted(bool granted)
    {
        SetAccessGranted(granted, false);
    }

    /// <summary>开发测试按钮可直接绑定：解锁打字页面。</summary>
    public void GrantAccessForTesting()
    {
        SetAccessGranted(true);
    }

    /// <summary>开发测试按钮可直接绑定：锁定打字页面。</summary>
    public void RevokeAccessForTesting()
    {
        SetAccessGranted(false);
    }

    private void SetAccessGranted(bool granted, bool forceNotify)
    {
        bool changed = _accessGranted != granted;
        _accessGranted = granted;

        if (keyboardInputHandler != null)
        {
            keyboardInputHandler.SetInputEnabled(granted);
        }

        if (gameplayController != null)
        {
            gameplayController.SetAccessGranted(granted);
        }

        for (int i = 0; i < interactiveControls.Length; i++)
        {
            Selectable control = interactiveControls[i];
            if (control == null) continue;
            control.interactable = granted && (i >= _originalInteractableStates.Length || _originalInteractableStates[i]);
        }

        if (accessLockedNotice != null)
        {
            accessLockedNotice.SetActive(!granted);
        }

        if (changed || forceNotify)
        {
            if (AccessGrantedChanged != null) AccessGrantedChanged(granted);
            accessGrantedChanged.Invoke(granted);
        }
    }

    private void CacheOriginalInteractableStates()
    {
        _originalInteractableStates = new bool[interactiveControls == null ? 0 : interactiveControls.Length];
        for (int i = 0; i < _originalInteractableStates.Length; i++)
        {
            _originalInteractableStates[i] = interactiveControls[i] != null && interactiveControls[i].interactable;
        }
    }
}

[Serializable]
public sealed class AccessGrantedChangedEvent : UnityEvent<bool>
{
}
