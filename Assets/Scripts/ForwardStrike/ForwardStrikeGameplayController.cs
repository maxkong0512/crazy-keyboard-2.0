using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

/// <summary>
/// ForwardStrike 打字页面的专用暂停与 ControlBoard 键盘导航控制器。
/// 进入场景后隐藏 ControlBoard；Enter 打开并暂停；左右键切换按钮；Enter 执行；Esc 关闭并恢复。
/// </summary>
public sealed class ForwardStrikeGameplayController : MonoBehaviour
{
    [Header("ControlBoard")]
    [SerializeField] private GameObject controlPanel;
    [SerializeField] private Button[] menuButtons;
    [SerializeField] private int initialButtonIndex = 1;
    [Header("按钮颜色")]
    [SerializeField] private Color normalButtonColor = new Color(1f, 1f, 1f, 1f);
    [SerializeField] private Color highlightedButtonColor = new Color(1f, 0.86f, 0.35f, 1f);
    [SerializeField] private Color pressedButtonColor = new Color(0.9f, 0.65f, 0.12f, 1f);
    [SerializeField] private Color selectedButtonColor = new Color(1f, 0.86f, 0.35f, 1f);
    [SerializeField] private Color disabledButtonColor = new Color(0.78f, 0.78f, 0.78f, 0.5f);
    [SerializeField, Min(0f)] private float buttonColorFadeDuration = 0.1f;
    private RectTransform controlPanelRectTransform;

    [Header("ForwardStrike 依赖")]
    [SerializeField] private ForwardStrikeInputController inputController;
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private SentenceFocusHistoryController historyController;
    [SerializeField] private ForwardStrikePracticeCountController practiceCountController;

    [Header("行为")]
    [SerializeField] private bool hideMouse = true;
    [SerializeField] private bool pauseUnityTimeScale = true;

    private bool isOpen;
    private bool gameplayReady = true;
    private bool wasFighterSwitching;
    private int selectedButtonIndex;
    private float timeScaleBeforePause = 1f;
    private CursorLockMode previousCursorLockMode;
    private bool previousCursorVisible;
    private EventSystem eventSystem;
    private bool previousSendNavigationEvents;

    public bool IsOpen => isOpen;
    public int SelectedButtonIndex => selectedButtonIndex;

    private void Awake()
    {
        FindMissingReferences();
        CollectButtonsIfNeeded();
        if (controlPanel != null)
        {
            controlPanelRectTransform = controlPanel.GetComponent<RectTransform>();
        }
        ConfigureMenuButtons();
        previousCursorLockMode = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
        eventSystem = EventSystem.current;
        if (eventSystem != null)
        {
            // Enter 由本控制器统一提交，避免 InputSystemUIInputModule 与本控制器重复触发 OnClick。
            previousSendNavigationEvents = eventSystem.sendNavigationEvents;
            eventSystem.sendNavigationEvents = false;
        }
    }

    private void Start()
    {
        SetControlPanelVisible(false);
        SetGameplayCursorState();
        isOpen = false;
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        Mouse mouse = Mouse.current;
        if (keyboard == null && mouse == null)
        {
            return;
        }

        bool enterPressed = keyboard != null &&
            (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame);
        if (enterPressed)
        {
            string eventSystemSelection = EventSystem.current != null &&
                EventSystem.current.currentSelectedGameObject != null
                ? EventSystem.current.currentSelectedGameObject.name
                : "<none>";
            Debug.Log(
                $"[CK_ENTER] detected isOpen={isOpen} gameplayReady={gameplayReady} " +
                $"selectedIndex={selectedButtonIndex} eventSystemSelection={eventSystemSelection}",
                this);
        }

        bool fighterSwitching = fighterGroupController != null && fighterGroupController.IsSwitching;
        if (!gameplayReady)
        {
            if (enterPressed)
            {
                Debug.Log("[CK_ENTER] blocked: gameplayReady=false", this);
            }
            SetControlPanelInteractable(false);
            return;
        }
        if (practiceCountController == null)
        {
            practiceCountController = FindFirstObjectByType<ForwardStrikePracticeCountController>();
        }
        SetControlPanelInteractable(!fighterSwitching);

        bool fighterSwitchCompleted = wasFighterSwitching && !fighterSwitching;
        if (fighterSwitchCompleted && isOpen)
        {
            SetControlPanelInteractable(true);
            SelectButton(selectedButtonIndex);
            Debug.Log(
                $"[CK_NAV] Fighter switch completed; restored selected button " +
                $"index={selectedButtonIndex}",
                this);
        }
        wasFighterSwitching = fighterSwitching;

        if (isOpen && !fighterSwitching && mouse != null && mouse.leftButton.wasPressedThisFrame &&
            practiceCountController != null && practiceCountController.IsEditorOpen &&
            !practiceCountController.IsPointerInsideEditor(mouse.position.ReadValue()))
        {
            ConfirmPracticeCountEditorAndRestoreSelection();
            return;
        }

        if (isOpen && !fighterSwitching && mouse != null && mouse.leftButton.wasPressedThisFrame &&
            (practiceCountController == null || !practiceCountController.IsEditorOpen) &&
            !IsPointerInsideControlPanel(mouse.position.ReadValue()))
        {
            ResumeGameplay();
            return;
        }

        if (keyboard == null)
        {
            return;
        }

        if (keyboard.escapeKey.wasPressedThisFrame)
        {
            if (isOpen)
            {
                if (!fighterSwitching && practiceCountController != null && practiceCountController.IsEditorOpen)
                {
                    ConfirmPracticeCountEditorAndRestoreSelection();
                    return;
                }
                if (fighterSwitching)
                {
                    fighterGroupController.CancelPendingSwitch();
                    SetControlPanelInteractable(true);
                }
                else
                {
                    ResumeGameplay();
                }
            }
            return;
        }

        // 练习次数弹窗打开时，数字输入框接管数字、左右方向键和文本编辑；
        // Enter 只确认并关闭弹窗，不能继续操作底部 ControlPanel 按钮。
        if (isOpen && practiceCountController != null && practiceCountController.IsEditorOpen)
        {
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                ConfirmPracticeCountEditorAndRestoreSelection();
            }
            return;
        }

        // 动态加载期间严格只允许 Esc；其他键盘输入全部丢弃。
        if (fighterSwitching)
        {
            if (enterPressed)
            {
                Debug.Log("[CK_ENTER] blocked: fighter is switching", this);
            }
            return;
        }

        if (!isOpen)
        {
            if (keyboard.leftArrowKey.wasPressedThisFrame)
            {
                historyController?.RequestPreviousPage();
                return;
            }

            if (keyboard.rightArrowKey.wasPressedThisFrame)
            {
                historyController?.RequestNextPage();
                return;
            }

            if (enterPressed)
            {
                Debug.Log("[CK_ENTER] ControlPanel closed: Enter will open it", this);
                PauseGameplay();
            }
            return;
        }

        if (keyboard.leftArrowKey.wasPressedThisFrame)
        {
            Debug.Log($"[CK_NAV] Left detected beforeIndex={selectedButtonIndex}", this);
            SelectRelativeButton(-1);
            return;
        }

        if (keyboard.rightArrowKey.wasPressedThisFrame)
        {
            Debug.Log($"[CK_NAV] Right detected beforeIndex={selectedButtonIndex}", this);
            SelectRelativeButton(1);
            return;
        }

        if (enterPressed)
        {
            Debug.Log(
                $"[CK_ENTER] panel submit activating selected button index={selectedButtonIndex}",
                this);
            ActivateSelectedButton();
        }
    }

    private void ConfirmPracticeCountEditorAndRestoreSelection()
    {
        if (practiceCountController == null || !practiceCountController.IsEditorOpen)
        {
            return;
        }

        practiceCountController.ConfirmAndCloseEditor();

        // TMP_InputField 打开时会接管 EventSystem 选中对象；关闭后恢复原来的 ControlPanel 按钮。
        if (isOpen && !fighterGroupControllerIsSwitching())
        {
            SelectButton(selectedButtonIndex);
        }
    }

    private bool fighterGroupControllerIsSwitching()
    {
        return fighterGroupController != null && fighterGroupController.IsSwitching;
    }

    public void SetGameplayReady(bool ready)
    {
        gameplayReady = ready;
        if (!ready)
        {
            if (inputController != null)
            {
                inputController.ClearInput();
                inputController.SetInputEnabled(false);
            }
            SetControlPanelInteractable(false);
            return;
        }

        if (!isOpen && inputController != null)
        {
            inputController.SetInputEnabled(true);
        }
        SetControlPanelInteractable(true);
    }

    public void ToggleGameplay()
    {
        if (isOpen)
        {
            ResumeGameplay();
        }
        else
        {
            PauseGameplay();
        }
    }

    public void PauseGameplay()
    {
        if (isOpen)
        {
            return;
        }

        isOpen = true;
        if (pauseUnityTimeScale)
        {
            timeScaleBeforePause = Time.timeScale;
            Time.timeScale = 0f;
        }

        if (inputController != null)
        {
            inputController.ClearInput();
            inputController.SetInputEnabled(false);
        }
        if (fighterGroupController != null)
        {
            fighterGroupController.StopAttackAndReturnToIdle();
        }
        if (audioController != null)
        {
            audioController.PauseAudio();
        }

        SetControlPanelVisible(true);
        SelectButton(initialButtonIndex);
        SetMenuCursorState();
    }

    public void ResumeGameplay()
    {
        if (!isOpen)
        {
            return;
        }

        isOpen = false;
        SetControlPanelVisible(false);
        if (pauseUnityTimeScale)
        {
            Time.timeScale = timeScaleBeforePause;
        }
        if (audioController != null)
        {
            audioController.ResumeAudio();
        }
        if (inputController != null)
        {
            inputController.SetInputEnabled(true);
        }
        SetGameplayCursorState();
    }

    private void SelectRelativeButton(int direction)
    {
        if (menuButtons == null || menuButtons.Length == 0)
        {
            Debug.Log("[CK_NAV] selection failed: menuButtons is empty", this);
            return;
        }

        int beforeIndex = selectedButtonIndex;
        int next = selectedButtonIndex + direction;
        if (next < 0)
        {
            next = menuButtons.Length - 1;
        }
        else if (next >= menuButtons.Length)
        {
            next = 0;
        }
        Debug.Log($"[CK_NAV] relative selection direction={direction} beforeIndex={beforeIndex} nextIndex={next}", this);
        SelectButton(next);
    }

    private void SelectButton(int index)
    {
        if (menuButtons == null || menuButtons.Length == 0)
        {
            Debug.Log("[CK_NAV] SelectButton failed: menuButtons is empty", this);
            return;
        }

        selectedButtonIndex = Mathf.Clamp(index, 0, menuButtons.Length - 1);
        Button button = menuButtons[selectedButtonIndex];
        Debug.Log(
            $"[CK_NAV] SelectButton index={selectedButtonIndex} " +
            $"button={(button != null ? button.name : "<null>")}",
            this);
        if (button == null || !button.gameObject.activeInHierarchy)
        {
            Debug.Log(
                $"[CK_NAV] SelectButton stopped: button missing or inactive " +
                $"button={(button != null ? button.name : "<null>")}",
                this);
            return;
        }

        EventSystem eventSystem = EventSystem.current;
        if (eventSystem != null)
        {
            eventSystem.SetSelectedGameObject(button.gameObject);
            Debug.Log(
                $"[CK_NAV] EventSystem selection set to={eventSystem.currentSelectedGameObject?.name ?? "<none>"}",
                this);
        }
        button.Select();
        Debug.Log($"[CK_NAV] Button.Select completed button={button.name}", button);
    }

    /// <summary>
    /// 供鼠标 PointerEnter 调用。鼠标悬停等同于把该按钮设为当前选中按钮；
    /// PointerExit 不会清除选中状态，因此鼠标离开后仍保留 Selected Color。
    /// </summary>
    public void SelectButtonFromPointer(Button button)
    {
        if (!isOpen || button == null || menuButtons == null)
        {
            return;
        }

        for (int i = 0; i < menuButtons.Length; i++)
        {
            if (menuButtons[i] == button)
            {
                SelectButton(i);
                return;
            }
        }
    }

    private void ActivateSelectedButton()
    {
        if (fighterGroupController != null && fighterGroupController.IsSwitching)
        {
            Debug.Log("[CK_ENTER] activation blocked inside ActivateSelectedButton: fighter is switching", this);
            return;
        }

        if (menuButtons == null || menuButtons.Length == 0)
        {
            Debug.Log("[CK_ENTER] activation failed: menuButtons is empty", this);
            return;
        }

        Button button = null;
        EventSystem eventSystem = EventSystem.current;
        string selectedObjectName = eventSystem != null && eventSystem.currentSelectedGameObject != null
            ? eventSystem.currentSelectedGameObject.name
            : "<none>";
        if (eventSystem != null && eventSystem.currentSelectedGameObject != null)
        {
            button = eventSystem.currentSelectedGameObject.GetComponent<Button>();
            if (button == null)
            {
                button = eventSystem.currentSelectedGameObject.GetComponentInParent<Button>();
            }

            if (button != null)
            {
                for (int i = 0; i < menuButtons.Length; i++)
                {
                    if (menuButtons[i] == button)
                    {
                        selectedButtonIndex = i;
                        break;
                    }
                }
            }
        }

        if (button == null || !IsMenuButton(button))
        {
            if (selectedButtonIndex < 0 || selectedButtonIndex >= menuButtons.Length)
            {
                Debug.Log(
                    $"[CK_ENTER] activation failed: invalid selectedIndex={selectedButtonIndex} " +
                    $"eventSystemSelection={selectedObjectName}",
                    this);
                return;
            }
            button = menuButtons[selectedButtonIndex];
        }

        if (button == null)
        {
            Debug.Log($"[CK_ENTER] activation failed: resolved button is null index={selectedButtonIndex}", this);
            return;
        }

        Debug.Log(
            $"[CK_ENTER] resolved button={button.name} index={selectedButtonIndex} " +
            $"interactable={button.interactable} active={button.gameObject.activeInHierarchy} " +
            $"persistentOnClickCount={button.onClick.GetPersistentEventCount()}",
            button);

        if (button.interactable)
        {
            ForwardStrikeButtonPressFeedback feedback =
                button.GetComponent<ForwardStrikeButtonPressFeedback>();
            if (feedback == null)
            {
                feedback = button.gameObject.AddComponent<ForwardStrikeButtonPressFeedback>();
            }
            feedback.PlayPressedEffect();

            button.onClick.Invoke();
            Debug.Log($"[CK_ENTER] onClick invoked button={button.name}", button);

            // 文章切换按钮只执行切换，不自动关闭面板或恢复游戏。
            // 用户需要按 Esc 才能退出 ControlBoard 并继续输入。
            if (isOpen)
            {
                if (pauseUnityTimeScale)
                {
                    Time.timeScale = 0f;
                }
                SetControlPanelVisible(true);
                SetMenuCursorState();
            }
        }
    }

    private bool IsMenuButton(Button candidate)
    {
        if (candidate == null || menuButtons == null)
        {
            return false;
        }

        for (int i = 0; i < menuButtons.Length; i++)
        {
            if (menuButtons[i] == candidate)
            {
                return true;
            }
        }

        return false;
    }

    private void SetControlPanelVisible(bool visible)
    {
        if (controlPanel != null)
        {
            controlPanel.SetActive(visible);
        }
    }

    private void SetControlPanelInteractable(bool interactable)
    {
        if (menuButtons == null) return;
        for (int i = 0; i < menuButtons.Length; i++)
        {
            Button button = menuButtons[i];
            if (button != null) button.interactable = interactable;
        }
    }

    private void SetGameplayCursorState()
    {
        if (!hideMouse)
        {
            return;
        }

        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }

    private void SetMenuCursorState()
    {
        Cursor.visible = true;
        Cursor.lockState = CursorLockMode.None;
    }

    private bool IsPointerInsideControlPanel(Vector2 screenPosition)
    {
        if (controlPanelRectTransform == null || !controlPanelRectTransform.gameObject.activeInHierarchy)
        {
            return false;
        }

        Canvas canvas = controlPanelRectTransform.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;
        return RectTransformUtility.RectangleContainsScreenPoint(
            controlPanelRectTransform,
            screenPosition,
            eventCamera);
    }

    private void FindMissingReferences()
    {
        if (inputController == null) inputController = FindFirstObjectByType<ForwardStrikeInputController>();
        if (fighterGroupController == null) fighterGroupController = FindFirstObjectByType<ForwardStrikeFighterGroupController>();
        if (audioController == null) audioController = FindFirstObjectByType<SentenceFocusAudioController>();
        if (historyController == null) historyController = FindFirstObjectByType<SentenceFocusHistoryController>();
        if (practiceCountController == null) practiceCountController = FindFirstObjectByType<ForwardStrikePracticeCountController>();
    }

    private void CollectButtonsIfNeeded()
    {
        if (menuButtons == null || menuButtons.Length == 0)
        {
            if (controlPanel != null)
            {
                menuButtons = controlPanel.GetComponentsInChildren<Button>(true);
            }
        }
    }

    private void ConfigureMenuButtons()
    {
        if (menuButtons == null)
        {
            return;
        }

        for (int i = 0; i < menuButtons.Length; i++)
        {
            Button button = menuButtons[i];
            if (button == null)
            {
                continue;
            }

            ColorBlock colors = button.colors;
            colors.normalColor = normalButtonColor;
            colors.highlightedColor = highlightedButtonColor;
            colors.pressedColor = pressedButtonColor;
            colors.selectedColor = selectedButtonColor;
            colors.disabledColor = disabledButtonColor;
            colors.fadeDuration = buttonColorFadeDuration;
            button.colors = colors;

            ForwardStrikeMenuButtonPointerSelection pointerSelection =
                button.GetComponent<ForwardStrikeMenuButtonPointerSelection>();
            if (pointerSelection == null)
            {
                pointerSelection = button.gameObject.AddComponent<ForwardStrikeMenuButtonPointerSelection>();
            }
            pointerSelection.Initialize(this);

            ForwardStrikeButtonPressFeedback feedback =
                button.GetComponent<ForwardStrikeButtonPressFeedback>();
            if (feedback == null)
            {
                feedback = button.gameObject.AddComponent<ForwardStrikeButtonPressFeedback>();
            }
            feedback.Initialize();
        }
    }

    private void OnDestroy()
    {
        if (eventSystem != null)
        {
            eventSystem.sendNavigationEvents = previousSendNavigationEvents;
        }
        if (hideMouse)
        {
            Cursor.lockState = previousCursorLockMode;
            Cursor.visible = previousCursorVisible;
        }
        Time.timeScale = 1f;
    }
}
