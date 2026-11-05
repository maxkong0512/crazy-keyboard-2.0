using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 控制主菜单 Logout 区域的右侧抽屉动画。
/// 不占用现有 LogoutButton；LogoutButton 仍由认证门禁负责退出登录。
/// </summary>
public sealed class ForwardStrikeLogoutDrawerController : MonoBehaviour
{
    public static ForwardStrikeLogoutDrawerController Instance { get; private set; }

    [Header("UI 引用")]
    [Tooltip("需要整体向右收回、向左展开的 Logout 父级 RectTransform。为空时使用当前对象。")]
    [SerializeField] private RectTransform drawer;
    [Tooltip("你布置的独立抽屉把手按钮，不要绑定现有 LogoutButton。")]
    [SerializeField] private Button toggleButton;

    [Header("动画")]
    [Tooltip("抽屉收回时相对于展开位置的水平偏移量。正数向右收回，负数向左收回。通常填写抽屉主体宽度减去把手可见宽度。")]
    [SerializeField] private float collapsedOffsetX = -600f;
    [SerializeField, Min(0f)] private float animationDuration = 0.25f;
    [SerializeField] private AnimationCurve animationCurve = null;
    [SerializeField] private bool startCollapsed = true;
    [SerializeField] private bool useUnscaledTime = true;
    [Tooltip("启用后，抽屉收回时隐藏 Drawer 下除 Toggle Button 外的所有子对象；展开时恢复显示。")]
    [SerializeField] private bool hideOtherObjectsWhenCollapsed = true;

    private Vector2 expandedPosition;
    private Coroutine animationRoutine;
    private bool initialized;
    private bool isCollapsed;
    private readonly List<GameObject> drawerContentObjects = new List<GameObject>();
    private readonly List<bool> drawerContentInitialStates = new List<bool>();

    public bool IsCollapsed => isCollapsed;
    public bool IsAnimating => animationRoutine != null;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (drawer == null) drawer = transform as RectTransform;
        if (animationCurve == null || animationCurve.length == 0)
        {
            animationCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);
        }

        if (drawer != null)
        {
            expandedPosition = drawer.anchoredPosition;
            CacheDrawerContentObjects();
        }

        if (toggleButton != null)
        {
            toggleButton.onClick.RemoveListener(ToggleDrawer);
            toggleButton.onClick.AddListener(ToggleDrawer);
        }

        initialized = true;
        if (startCollapsed) CollapseImmediate();
        else ExpandImmediate();
    }

    private void OnDestroy()
    {
        if (toggleButton != null) toggleButton.onClick.RemoveListener(ToggleDrawer);
        if (Instance == this) Instance = null;
    }

    public void ToggleDrawer()
    {
        if (!initialized || drawer == null || IsAnimating) return;
        if (isCollapsed) Expand();
        else Collapse();
    }

    public void Expand()
    {
        PlayTo(expandedPosition, false);
    }

    public void Collapse()
    {
        PlayTo(GetCollapsedPosition(), true);
    }

    public void ExpandImmediate()
    {
        StopAnimation();
        if (drawer == null) return;
        drawer.anchoredPosition = expandedPosition;
        SetDrawerContentVisible(true);
        isCollapsed = false;
    }

    public void CollapseImmediate()
    {
        StopAnimation();
        if (drawer == null) return;
        drawer.anchoredPosition = GetCollapsedPosition();
        SetDrawerContentVisible(false);
        isCollapsed = true;
    }

    /// <summary>
    /// 供开始练习按钮在切换 PlayScene 前调用。立即收回，避免切场景时抽屉停在展开状态。
    /// </summary>
    public void CollapseBeforeSceneChange()
    {
        CollapseImmediate();
    }

    private void PlayTo(Vector2 target, bool targetCollapsed)
    {
        if (drawer == null) return;
        StopAnimation();
        SetDrawerContentVisible(!targetCollapsed);
        animationRoutine = StartCoroutine(AnimateTo(target, targetCollapsed));
    }

    private IEnumerator AnimateTo(Vector2 target, bool targetCollapsed)
    {
        Vector2 start = drawer.anchoredPosition;
        float duration = Mathf.Max(0f, animationDuration);
        if (duration <= 0f)
        {
            drawer.anchoredPosition = target;
            isCollapsed = targetCollapsed;
            animationRoutine = null;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float normalized = Mathf.Clamp01(elapsed / duration);
            float eased = animationCurve == null ? normalized : animationCurve.Evaluate(normalized);
            drawer.anchoredPosition = Vector2.LerpUnclamped(start, target, eased);
            yield return null;
        }

        drawer.anchoredPosition = target;
        isCollapsed = targetCollapsed;
        animationRoutine = null;
    }

    private Vector2 GetCollapsedPosition()
    {
        return expandedPosition + Vector2.right * collapsedOffsetX;
    }

    private void StopAnimation()
    {
        if (animationRoutine == null) return;
        StopCoroutine(animationRoutine);
        animationRoutine = null;
    }

    private void CacheDrawerContentObjects()
    {
        drawerContentObjects.Clear();
        drawerContentInitialStates.Clear();
        if (drawer == null) return;

        Transform[] descendants = drawer.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < descendants.Length; i++)
        {
            Transform item = descendants[i];
            if (item == drawer || IsToggleButtonOrChild(item)) continue;
            drawerContentObjects.Add(item.gameObject);
            drawerContentInitialStates.Add(item.gameObject.activeSelf);
        }
    }

    private bool IsToggleButtonOrChild(Transform item)
    {
        if (toggleButton == null || item == null) return false;
        Transform toggleTransform = toggleButton.transform;
        return item == toggleTransform || item.IsChildOf(toggleTransform);
    }

    private void SetDrawerContentVisible(bool visible)
    {
        if (!hideOtherObjectsWhenCollapsed) return;
        if (drawerContentObjects.Count == 0) CacheDrawerContentObjects();

        for (int i = 0; i < drawerContentObjects.Count; i++)
        {
            GameObject item = drawerContentObjects[i];
            if (item == null) continue;
            item.SetActive(visible ? drawerContentInitialStates[i] : false);
        }
    }
}
