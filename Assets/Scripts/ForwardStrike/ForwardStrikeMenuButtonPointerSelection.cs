using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ControlPanel 按钮的鼠标悬停选择桥接器。
/// 鼠标进入按钮时同步 EventSystem 当前选中对象；鼠标离开时不清除选中状态，
/// 因此最后一个按钮会继续显示 Selected Color。
/// </summary>
[RequireComponent(typeof(Button))]
public sealed class ForwardStrikeMenuButtonPointerSelection : MonoBehaviour, IPointerEnterHandler
{
    private Button button;
    private ForwardStrikeGameplayController gameplayController;

    public void Initialize(ForwardStrikeGameplayController controller)
    {
        gameplayController = controller;
        button = GetComponent<Button>();
    }

    private void Awake()
    {
        button = GetComponent<Button>();
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        if (button == null || !button.interactable || !button.gameObject.activeInHierarchy)
        {
            return;
        }

        if (gameplayController != null)
        {
            gameplayController.SelectButtonFromPointer(button);
            return;
        }

        EventSystem.current?.SetSelectedGameObject(button.gameObject);
        button.Select();
    }
}
