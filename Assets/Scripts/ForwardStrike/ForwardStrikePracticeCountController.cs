using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 管理每篇文章的练习次数设置。
/// 弹窗、按钮和输入框由场景预先制作并通过 Inspector 绑定，本脚本只负责显示、交互和数据保存。
/// </summary>
public sealed class ForwardStrikePracticeCountController : MonoBehaviour
{
    public const int MinPracticeCount = 1;
    public const int MaxPracticeCount = 24;

    [Header("默认值与用户资料")]
    [SerializeField, Min(1)] private int defaultPracticeCount = 1;
    [SerializeField] private ForwardStrikeUserProfileStore profileStore;

    [Header("ControlBoard 显示")]
    [SerializeField] private Button displayButton;
    [SerializeField] private TMP_Text displayText;

    [Header("场景中的练习次数弹窗")]
    [Tooltip("请绑定场景中预先制作的 PracticeCountPopup 根对象，并在场景中将它设置为隐藏。")]
    [SerializeField] private GameObject popupRoot;
    [SerializeField] private Button minusButton;
    [SerializeField] private Button plusButton;
    [SerializeField] private TMP_InputField countInput;

    private int practiceCount = MinPracticeCount;
    private bool initialized;
    private bool listenersBound;

    public int PracticeCount
    {
        get
        {
            EnsureInitialized();
            return practiceCount;
        }
    }

    public bool IsEditorOpen => popupRoot != null && popupRoot.activeSelf;

    private void Awake()
    {
        EnsureInitialized();
        BindPopupListeners();
        HidePopup();
    }

    private void Start()
    {
        EnsureInitialized();
        BindPopupListeners();
        HidePopup();
        UpdateDisplay();
    }

    public void OpenEditor()
    {
        EnsureInitialized();
        if (popupRoot == null)
        {
            Debug.LogWarning("ForwardStrikePracticeCountController：没有绑定 PracticeCountPopup。", this);
            return;
        }

        SyncInputFromValue();
        popupRoot.SetActive(true);
        if (countInput != null)
        {
            countInput.contentType = TMP_InputField.ContentType.IntegerNumber;
            countInput.characterValidation = TMP_InputField.CharacterValidation.Integer;
            countInput.Select();
            countInput.ActivateInputField();
            countInput.selectionAnchorPosition = 0;
            countInput.selectionFocusPosition = countInput.text.Length;
        }
    }

    public void ConfirmAndCloseEditor()
    {
        if (!IsEditorOpen) return;
        CommitInputValue();
        HidePopup();
        UpdateDisplay();
    }

    public bool IsPointerInsideEditor(Vector2 screenPosition)
    {
        if (!IsEditorOpen) return false;
        RectTransform rect = popupRoot.GetComponent<RectTransform>();
        if (rect == null) return false;
        Canvas canvas = rect.GetComponentInParent<Canvas>();
        Camera eventCamera = canvas != null && canvas.renderMode != RenderMode.ScreenSpaceOverlay
            ? canvas.worldCamera
            : null;
        return RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, eventCamera);
    }

    public void Increase()
    {
        CommitInputValue();
        practiceCount = Mathf.Min(MaxPracticeCount, practiceCount + 1);
        SyncInputFromValue();
        UpdateDisplay();
    }

    public void Decrease()
    {
        CommitInputValue();
        practiceCount = Mathf.Max(MinPracticeCount, practiceCount - 1);
        SyncInputFromValue();
        UpdateDisplay();
    }

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        defaultPracticeCount = Mathf.Clamp(defaultPracticeCount, MinPracticeCount, MaxPracticeCount);

        if (profileStore == null) profileStore = FindFirstObjectByType<ForwardStrikeUserProfileStore>();
        if (profileStore != null)
        {
            practiceCount = Mathf.Clamp(profileStore.CurrentProfile.practiceRepetitionsPerArticle,
                MinPracticeCount, MaxPracticeCount);
        }
        else
        {
            practiceCount = defaultPracticeCount;
        }

        if (displayButton == null)
        {
            Button[] buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            for (int i = 0; i < buttons.Length; i++)
            {
                if (buttons[i] != null && buttons[i].name == "Mode")
                {
                    displayButton = buttons[i];
                    break;
                }
            }
        }
        if (displayText == null && displayButton != null)
        {
            displayText = displayButton.GetComponentInChildren<TMP_Text>(true);
        }
    }

    private void BindPopupListeners()
    {
        if (listenersBound) return;
        if (minusButton == null || plusButton == null || countInput == null)
        {
            return;
        }

        minusButton.onClick.AddListener(Decrease);
        plusButton.onClick.AddListener(Increase);
        countInput.onEndEdit.AddListener(OnInputEndEdit);
        listenersBound = true;
    }

    private void OnInputEndEdit(string value)
    {
        CommitInputValue();
    }

    private void CommitInputValue()
    {
        if (countInput != null && int.TryParse(countInput.text, out int parsed))
        {
            practiceCount = Mathf.Clamp(parsed, MinPracticeCount, MaxPracticeCount);
        }
        else
        {
            practiceCount = Mathf.Clamp(practiceCount, MinPracticeCount, MaxPracticeCount);
        }

        SyncInputFromValue();
        if (profileStore != null)
        {
            profileStore.SetPracticeRepetitionsPerArticle(practiceCount);
        }
    }

    private void SyncInputFromValue()
    {
        if (countInput != null)
        {
            countInput.SetTextWithoutNotify(practiceCount.ToString());
        }
    }

    private void UpdateDisplay()
    {
        if (displayText != null)
        {
            displayText.text = "每篇：" + practiceCount + "次";
        }
    }

    private void HidePopup()
    {
        if (popupRoot != null)
        {
            popupRoot.SetActive(false);
        }
    }
}
