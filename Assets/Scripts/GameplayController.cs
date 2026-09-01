using System;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;

/// <summary>Gameplay 菜单选中框的移动方向。具体的二维布局与焦点计算由未来的菜单 UI 模块实现。</summary>
public enum GameplayMenuMoveDirection
{
    Up = 0,
    Down = 1,
    Left = 2,
    Right = 3
}

/// <summary>供 Inspector 绑定 Gameplay 菜单显示/隐藏状态的事件。</summary>
[Serializable]
public sealed class GameplayMenuVisibilityEvent : UnityEvent<bool>
{
}

/// <summary>供代码订阅 Gameplay 菜单方向移动请求的事件。</summary>
[Serializable]
public sealed class GameplayMenuMoveEvent : UnityEvent<GameplayMenuMoveDirection>
{
}

/// <summary>
/// 打字练习的控制中枢。
/// 
/// 本组件管理“正常打字”和“Gameplay 菜单已打开”两种状态，并将键盘快捷键与鼠标按钮汇聚至同一组公开方法。
/// 它不实现文章队列、打字模式、键盘模型库或菜单 UI；这些系统只需订阅本组件的事件接口即可。
/// </summary>
public sealed class GameplayController : MonoBehaviour
{
    [SerializeField]
    [Tooltip("当前练习使用的输入组件。打开 Gameplay 菜单时将禁用其字母输入；关闭菜单时恢复。")]
    private KeyboardInputHandler keyboardInputHandler;

    [SerializeField]
    [Tooltip("是否在暂停菜单打开时将 Time.timeScale 设为 0。若项目改用自定义时间系统，可取消勾选。")]
    private bool pauseUnityTimeScale = true;

    [Header("文章滚动事件接口")]
    [SerializeField] private UnityEvent onArticleScrollUpRequested = new UnityEvent();
    [SerializeField] private UnityEvent onArticleScrollDownRequested = new UnityEvent();

    [Header("Inspector 事件接口")]
    [SerializeField] private GameplayMenuVisibilityEvent onGameplayMenuVisibilityChanged = new GameplayMenuVisibilityEvent();
    [SerializeField] private GameplayMenuMoveEvent onMenuMoveRequested = new GameplayMenuMoveEvent();
    [SerializeField] private UnityEvent onMenuNextRequested = new UnityEvent();
    [SerializeField] private UnityEvent onMenuActivateRequested = new UnityEvent();
    [SerializeField] private UnityEvent onNextArticleRequested = new UnityEvent();
    [SerializeField] private UnityEvent onPreviousArticleRequested = new UnityEvent();
    [SerializeField] private UnityEvent onNextTypingModeRequested = new UnityEvent();
    [SerializeField] private UnityEvent onPreviousTypingModeRequested = new UnityEvent();
    [SerializeField] private UnityEvent onKeyboardModelSwitchRequested = new UnityEvent();

    private bool _isGameplayMenuOpen;
    private float _timeScaleBeforePause = 1f;
    private bool _accessGranted = true;

    /// <summary>供 UI 判断显示“暂停”还是“继续”图标。</summary>
    public bool IsGameplayMenuOpen
    {
        get { return _isGameplayMenuOpen; }
    }

    /// <summary>当前是否允许 Gameplay 快捷键和控制接口执行。</summary>
    public bool IsAccessGranted
    {
        get { return _accessGranted; }
    }

    /// <summary>由 TypingPageAccessAdapter 或未来 AccessGate 调用。</summary>
    public void SetAccessGranted(bool granted)
    {
        _accessGranted = granted;
        if (!granted && _isGameplayMenuOpen)
        {
            ResumeGameplay();
        }
    }

    /// <summary>代码订阅：菜单显示状态发生变化。</summary>
    public event Action<bool> GameplayMenuVisibilityChanged;

    /// <summary>代码订阅：菜单焦点请求向指定方向移动。</summary>
    public event Action<GameplayMenuMoveDirection> MenuMoveRequested;

    /// <summary>代码订阅：菜单焦点按“从左到右、换行、末尾回首项”规则移动到下一项。</summary>
    public event Action MenuNextRequested;

    /// <summary>代码订阅：请求执行当前菜单选中项。</summary>
    public event Action MenuActivateRequested;

    /// <summary>代码订阅：请求切换待打列表的下一篇文章。</summary>
    public event Action NextArticleRequested;

    /// <summary>代码订阅：请求切换待打列表的上一篇文章。</summary>
    public event Action PreviousArticleRequested;

    /// <summary>代码订阅：请求切换到下一个打字模式。</summary>
    public event Action NextTypingModeRequested;

    /// <summary>代码订阅：请求切换到上一个打字模式。</summary>
    public event Action PreviousTypingModeRequested;

    /// <summary>代码订阅：请求切换下一套键盘模型。</summary>
    public event Action KeyboardModelSwitchRequested;

    /// <summary>菜单关闭时按上键，请求文章内容向上滚动。</summary>
    public event Action ArticleScrollUpRequested;

    /// <summary>菜单关闭时按下键，请求文章内容向下滚动。</summary>
    public event Action ArticleScrollDownRequested;

    private void Update()
    {
        if (!_accessGranted)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        bool hasControlModifier = HasControlModifier(keyboard);
        if (hasControlModifier)
        {
            HandleControlShortcut(keyboard);
            return;
        }

        // Enter（含小键盘 Enter）与鼠标播放/暂停按钮共用 ToggleGameplayMenu，保证状态转换完全一致。
        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            ToggleGameplayMenu();
            return;
        }

        if (!_isGameplayMenuOpen)
        {
            HandleArticleScrollNavigation(keyboard);
            return;
        }

        HandleOpenMenuNavigation(keyboard);
    }

    /// <summary>
    /// 鼠标“播放/暂停”按钮应直接绑定此方法。
    /// 菜单关闭时：暂停练习并打开 Gameplay 菜单；菜单打开时：关闭菜单并继续练习。
    /// </summary>
    public void ToggleGameplayMenu()
    {
        if (!_accessGranted)
        {
            return;
        }

        if (_isGameplayMenuOpen)
        {
            ResumeGameplay();
        }
        else
        {
            PauseGameplay();
        }
    }

    /// <summary>打开 Gameplay 菜单并暂停练习。菜单已打开时不重复发布事件。</summary>
    public void PauseGameplay()
    {
        if (_isGameplayMenuOpen)
        {
            return;
        }

        _isGameplayMenuOpen = true;
        if (keyboardInputHandler != null)
        {
            keyboardInputHandler.SetInputEnabled(false);
        }

        if (pauseUnityTimeScale)
        {
            _timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
        }

        NotifyGameplayMenuVisibilityChanged(true);
    }

    /// <summary>关闭 Gameplay 菜单并恢复练习。菜单未打开时不重复发布事件。</summary>
    public void ResumeGameplay()
    {
        if (!_isGameplayMenuOpen)
        {
            return;
        }

        _isGameplayMenuOpen = false;
        if (pauseUnityTimeScale)
        {
            Time.timeScale = _timeScaleBeforePause;
        }

        if (keyboardInputHandler != null)
        {
            keyboardInputHandler.SetInputEnabled(true);
        }

        NotifyGameplayMenuVisibilityChanged(false);
    }

    /// <summary>按钮可直接挂载：请求待打列表切换到下一篇文章。</summary>
    public void RequestNextArticle()
    {
        if (!_accessGranted) return;
        if (NextArticleRequested != null)
        {
            NextArticleRequested();
        }

        onNextArticleRequested.Invoke();
    }

    /// <summary>按钮可直接挂载：请求待打列表切换到上一篇文章。</summary>
    public void RequestPreviousArticle()
    {
        if (!_accessGranted) return;
        if (PreviousArticleRequested != null)
        {
            PreviousArticleRequested();
        }

        onPreviousArticleRequested.Invoke();
    }

    /// <summary>按钮可直接挂载：请求切换到下一个打字模式。</summary>
    public void RequestNextTypingMode()
    {
        if (!_accessGranted) return;
        if (NextTypingModeRequested != null)
        {
            NextTypingModeRequested();
        }

        onNextTypingModeRequested.Invoke();
    }

    /// <summary>按钮可直接挂载：请求切换到上一个打字模式。</summary>
    public void RequestPreviousTypingMode()
    {
        if (!_accessGranted) return;
        if (PreviousTypingModeRequested != null)
        {
            PreviousTypingModeRequested();
        }

        onPreviousTypingModeRequested.Invoke();
    }

    /// <summary>按钮可直接挂载：请求切换到下一套键盘模型。</summary>
    public void RequestKeyboardModelSwitch()
    {
        if (!_accessGranted) return;
        if (KeyboardModelSwitchRequested != null)
        {
            KeyboardModelSwitchRequested();
        }

        onKeyboardModelSwitchRequested.Invoke();
    }

    /// <summary>按钮可直接挂载：请求菜单选中框向上移动。</summary>
    public void MoveGameplayMenuUp()
    {
        RequestMenuMove(GameplayMenuMoveDirection.Up);
    }

    /// <summary>按钮可直接挂载：请求菜单选中框向下移动。</summary>
    public void MoveGameplayMenuDown()
    {
        RequestMenuMove(GameplayMenuMoveDirection.Down);
    }

    /// <summary>按钮可直接挂载：请求菜单选中框向左移动。</summary>
    public void MoveGameplayMenuLeft()
    {
        RequestMenuMove(GameplayMenuMoveDirection.Left);
    }

    /// <summary>按钮可直接挂载：请求菜单选中框向右移动。</summary>
    public void MoveGameplayMenuRight()
    {
        RequestMenuMove(GameplayMenuMoveDirection.Right);
    }

    /// <summary>
    /// 按钮可直接挂载：请求菜单按左至右顺序移动到下一项。
    /// 右侧到边界后换到下一行最左项；最后一项后回到首项的实际焦点规则由菜单 UI 解释。
    /// </summary>
    public void RequestNextGameplayMenuItem()
    {
        if (MenuNextRequested != null)
        {
            MenuNextRequested();
        }

        onMenuNextRequested.Invoke();
    }

    /// <summary>按钮可直接挂载：请求执行 Gameplay 菜单当前选中功能。</summary>
    public void ActivateSelectedGameplayMenuItem()
    {
        if (MenuActivateRequested != null)
        {
            MenuActivateRequested();
        }

        onMenuActivateRequested.Invoke();
    }

    private void HandleControlShortcut(Keyboard keyboard)
    {
        if (keyboard.rightArrowKey.wasPressedThisFrame)
        {
            RequestNextArticle();
            return;
        }

        if (keyboard.leftArrowKey.wasPressedThisFrame)
        {
            RequestPreviousArticle();
            return;
        }

        if (keyboard.upArrowKey.wasPressedThisFrame)
        {
            RequestPreviousTypingMode();
            return;
        }

        if (keyboard.downArrowKey.wasPressedThisFrame)
        {
            RequestNextTypingMode();
            return;
        }

        if (keyboard.tabKey.wasPressedThisFrame)
        {
            RequestKeyboardModelSwitch();
            return;
        }

        if (_isGameplayMenuOpen &&
            (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame))
        {
            ActivateSelectedGameplayMenuItem();
        }
    }

    private void HandleArticleScrollNavigation(Keyboard keyboard)
    {
        if (keyboard.upArrowKey.wasPressedThisFrame)
        {
            RequestArticleScrollUp();
            return;
        }

        if (keyboard.downArrowKey.wasPressedThisFrame)
        {
            RequestArticleScrollDown();
        }
    }

    private void RequestArticleScrollUp()
    {
        if (ArticleScrollUpRequested != null)
        {
            ArticleScrollUpRequested();
        }

        onArticleScrollUpRequested.Invoke();
    }

    private void RequestArticleScrollDown()
    {
        if (ArticleScrollDownRequested != null)
        {
            ArticleScrollDownRequested();
        }

        onArticleScrollDownRequested.Invoke();
    }

    private void HandleOpenMenuNavigation(Keyboard keyboard)
    {
        if (keyboard.upArrowKey.wasPressedThisFrame)
        {
            MoveGameplayMenuUp();
            return;
        }

        if (keyboard.downArrowKey.wasPressedThisFrame)
        {
            MoveGameplayMenuDown();
            return;
        }

        if (keyboard.leftArrowKey.wasPressedThisFrame)
        {
            MoveGameplayMenuLeft();
            return;
        }

        if (keyboard.rightArrowKey.wasPressedThisFrame)
        {
            MoveGameplayMenuRight();
            return;
        }

        if (keyboard.tabKey.wasPressedThisFrame)
        {
            RequestNextGameplayMenuItem();
        }
    }

    private void RequestMenuMove(GameplayMenuMoveDirection direction)
    {
        if (!_isGameplayMenuOpen)
        {
            return;
        }

        if (MenuMoveRequested != null)
        {
            MenuMoveRequested(direction);
        }

        onMenuMoveRequested.Invoke(direction);
    }

    private void NotifyGameplayMenuVisibilityChanged(bool isVisible)
    {
        if (GameplayMenuVisibilityChanged != null)
        {
            GameplayMenuVisibilityChanged(isVisible);
        }

        onGameplayMenuVisibilityChanged.Invoke(isVisible);
    }

    private static bool HasControlModifier(Keyboard keyboard)
    {
        return keyboard.ctrlKey.isPressed ||
               keyboard.leftMetaKey.isPressed ||
               keyboard.rightMetaKey.isPressed;
    }
}
