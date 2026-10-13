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
    [SerializeField] private int initialButtonIndex;
    private RectTransform controlPanelRectTransform;

    [Header("ForwardStrike 依赖")]
    [SerializeField] private ForwardStrikeInputController inputController;
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [SerializeField] private SentenceFocusAudioController audioController;

    [Header("行为")]
    [SerializeField] private bool hideMouse = true;
    [SerializeField] private bool pauseUnityTimeScale = true;

    private bool isOpen;
    private int selectedButtonIndex;
    private float timeScaleBeforePause = 1f;
    private CursorLockMode previousCursorLockMode;
    private bool previousCursorVisible;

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
        previousCursorLockMode = Cursor.lockState;
        previousCursorVisible = Cursor.visible;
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

        bool fighterSwitching = fighterGroupController != null && fighterGroupController.IsSwitching;
        SetControlPanelInteractable(!fighterSwitching);

        if (isOpen && !fighterSwitching && mouse != null && mouse.leftButton.wasPressedThisFrame &&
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

        // 动态加载期间严格只允许 Esc；其他键盘输入全部丢弃。
        if (fighterSwitching)
        {
            return;
        }

        if (!isOpen)
        {
            if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
            {
                PauseGameplay();
            }
            return;
        }

        if (keyboard.leftArrowKey.wasPressedThisFrame)
        {
            SelectRelativeButton(-1);
            return;
        }

        if (keyboard.rightArrowKey.wasPressedThisFrame)
        {
            SelectRelativeButton(1);
            return;
        }

        if (keyboard.enterKey.wasPressedThisFrame || keyboard.numpadEnterKey.wasPressedThisFrame)
        {
            ActivateSelectedButton();
        }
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
            return;
        }

        int next = selectedButtonIndex + direction;
        if (next < 0)
        {
            next = menuButtons.Length - 1;
        }
        else if (next >= menuButtons.Length)
        {
            next = 0;
        }
        SelectButton(next);
    }

    private void SelectButton(int index)
    {
        if (menuButtons == null || menuButtons.Length == 0)
        {
            return;
        }

        selectedButtonIndex = Mathf.Clamp(index, 0, menuButtons.Length - 1);
        Button button = menuButtons[selectedButtonIndex];
        if (button == null || !button.gameObject.activeInHierarchy)
        {
            return;
        }

        EventSystem eventSystem = EventSystem.current;
        if (eventSystem != null)
        {
            eventSystem.SetSelectedGameObject(button.gameObject);
        }
        button.Select();
    }

    private void ActivateSelectedButton()
    {
        if (fighterGroupController != null && fighterGroupController.IsSwitching)
        {
            return;
        }

        if (menuButtons == null || menuButtons.Length == 0 ||
            selectedButtonIndex < 0 || selectedButtonIndex >= menuButtons.Length)
        {
            return;
        }

        Button button = menuButtons[selectedButtonIndex];
        if (button != null && button.interactable)
        {
            button.onClick.Invoke();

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

    private void OnDestroy()
    {
        if (hideMouse)
        {
            Cursor.lockState = previousCursorLockMode;
            Cursor.visible = previousCursorVisible;
        }
        Time.timeScale = 1f;
    }
}
