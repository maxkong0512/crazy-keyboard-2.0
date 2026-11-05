using UnityEngine;
using UnityEngine.UI;
using UISwitcher;

/// <summary>
/// 将 UISwitcherOutlined Prefab 作为现有 Button 的状态显示器。
/// 外层 Button 继续负责鼠标、触摸、Enter 和业务切换；本组件不处理点击。
/// </summary>
[RequireComponent(typeof(UISwitcher.UISwitcher))]
public sealed class ForwardStrikeUISwitcherAdapter : MonoBehaviour
{
    public enum SwitchFunction
    {
        Pinyin,
        Narration,
        AttackSound
    }

    [Header("显示对应的功能")]
    [SerializeField] private SwitchFunction function;
    [SerializeField] private ControlBoard controlBoard;
    [SerializeField] private UISwitcher.UISwitcher switcher;

    private bool lastDisplayedValue;
    private bool hasDisplayedValue;

    public SwitchFunction Function => function;
    public UISwitcher.UISwitcher Switcher => switcher;

    private void Awake()
    {
        if (switcher == null)
        {
            switcher = GetComponent<UISwitcher.UISwitcher>();
        }

        if (controlBoard == null)
        {
            controlBoard = FindFirstObjectByType<ControlBoard>();
        }

        // UISwitcher 只作为外层 Button 的视觉子对象，不参与点击和导航。
        if (switcher != null)
        {
            switcher.interactable = false;
        }

        foreach (Graphic graphic in GetComponentsInChildren<Graphic>(true))
        {
            graphic.raycastTarget = false;
        }
    }

    private void Start()
    {
        SyncFromGameplayState();
    }

    private void Update()
    {
        // 原 Button 的鼠标、触摸或 Enter 逻辑改变状态后，下一帧同步显示。
        SyncFromGameplayState();
    }

    public void SyncFromGameplayState()
    {
        if (switcher == null)
        {
            return;
        }

        if (controlBoard == null)
        {
            controlBoard = FindFirstObjectByType<ControlBoard>();
        }

        if (controlBoard == null)
        {
            return;
        }

        bool enabled = ReadGameplayState();
        if (hasDisplayedValue && lastDisplayedValue == enabled && switcher.isOn == enabled)
        {
            return;
        }

        switcher.SetWithoutNotify(enabled);
        lastDisplayedValue = enabled;
        hasDisplayedValue = true;
    }

    private bool ReadGameplayState()
    {
        switch (function)
        {
            case SwitchFunction.Pinyin:
                return controlBoard.IsPinyinEnabled;
            case SwitchFunction.Narration:
                return controlBoard.IsNarrationEnabled;
            case SwitchFunction.AttackSound:
                return controlBoard.IsAttackSoundEnabled;
            default:
                return false;
        }
    }
}
