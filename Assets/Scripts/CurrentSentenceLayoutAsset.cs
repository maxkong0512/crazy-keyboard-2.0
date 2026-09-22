using TMPro;
using UnityEngine;

/// <summary>
/// CurrentSentenceStage 专用布局资源。
/// 只保存当前句的布局规则，不保存整篇文章的固定历史字符位置。
/// </summary>
[CreateAssetMenu(
    fileName = "CurrentSentenceLayout",
    menuName = "CK 2.0/Current Sentence Layout")]
public sealed class CurrentSentenceLayoutAsset : ScriptableObject
{
    public enum FlowDirection
    {
        TopToBottom,
        LeftToRight,
        RightToLeft
    }

    public enum EnterAnimation
    {
        None,
        FadeIn,
        ScaleIn,
        FadeAndScaleIn
    }

    [Header("布局身份")]
    [SerializeField] private string layoutId;
    [SerializeField] private string articleId;

    [Header("当前句容器")]
    [SerializeField] private Vector2 containerSize = new Vector2(500f, 100f);
    [SerializeField] private Vector2 containerAnchoredPosition = Vector2.zero;
    [SerializeField] private Vector2 centerOffset = Vector2.zero;
    [SerializeField] private FlowDirection flowDirection = FlowDirection.TopToBottom;

    [Header("字符布局规则")]
    [SerializeField] private Vector2 characterSlotSize = new Vector2(100f, 100f);
    [SerializeField] private float characterSpacing = 0f;
    [SerializeField] private float lineSpacing = 0f;
    [SerializeField] private bool centerCharacters = true;

    [Header("文字样式")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField, Min(1f)] private float fontSize = 64f;
    [SerializeField] private Color textColor = Color.white;

    [Header("当前句动画")]
    [SerializeField] private EnterAnimation enterAnimation = EnterAnimation.FadeIn;
    [SerializeField, Min(0f)] private float animationDuration = 0.18f;
    [SerializeField, Min(0f)] private float initialScale = 0.8f;

    public string LayoutId => layoutId;
    public string ArticleId => articleId;
    public Vector2 ContainerSize => containerSize;
    public Vector2 ContainerAnchoredPosition => containerAnchoredPosition;
    public Vector2 CenterOffset => centerOffset;
    public FlowDirection Direction => flowDirection;
    public Vector2 CharacterSlotSize => characterSlotSize;
    public float CharacterSpacing => characterSpacing;
    public float LineSpacing => lineSpacing;
    public bool CenterCharacters => centerCharacters;
    public TMP_FontAsset Font => font;
    public float FontSize => fontSize;
    public Color TextColor => textColor;
    public EnterAnimation Animation => enterAnimation;
    public float AnimationDuration => animationDuration;
    public float InitialScale => initialScale;
}
