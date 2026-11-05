using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>
/// ControlPanel 原有 Button 的鼠标悬停选择桥接器。
/// UISwitcher 只是 Button 的视觉子对象，不参与菜单导航。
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
