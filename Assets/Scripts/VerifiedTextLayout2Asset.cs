using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 已验证文字容器专用的 Layout2 资源。
/// 只保存字体、字号、动画和 articleIndex 对应的固定位置，不保存正文内容。
/// </summary>
[CreateAssetMenu(
    fileName = "VerifiedTextLayout2",
    menuName = "CK 2.0/Verified Text Layout 2")]
public sealed class VerifiedTextLayout2Asset : ScriptableObject
{
    [Serializable]
    public sealed class CharacterLayout
    {
        public int articleIndex;
        public Vector2 anchoredPosition;
        public Vector2 sizeDelta = new Vector2(100f, 100f);
        public float rotation;
    }

    public enum EnterAnimation
    {
        None,
        FadeIn,
        ScaleIn,
        FadeAndScaleIn
    }

    public enum LayoutMode
    {
        HorizontalGrid,
        VerticalGrid,
        Manual
    }

    public enum ReadingDirection
    {
        LeftToRight,
        RightToLeft,
        TopToBottom,
        BottomToTop
    }

    [Header("文章绑定")]
    [SerializeField] private string articleId;

    [Header("文字样式")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField, Min(1f)] private float fontSize = 64f;
    [SerializeField] private Color textColor = Color.white;

    [Header("进入动画")]
    [SerializeField] private EnterAnimation enterAnimation = EnterAnimation.FadeAndScaleIn;
    [SerializeField, Min(0f)] private float animationDuration = 0.24f;
    [SerializeField, Min(0f)] private float initialScale = 0.7f;

    [Header("历史文字容器")]
    [SerializeField] private Vector2 containerSize = new Vector2(500f, 300f);
    [SerializeField] private Vector2 containerAnchoredPosition = Vector2.zero;
    [SerializeField] private Vector2 centerOffset = Vector2.zero;

    [Header("规则化网格排版")]
    [SerializeField] private LayoutMode layoutMode = LayoutMode.HorizontalGrid;
    [SerializeField] private ReadingDirection readingDirection = ReadingDirection.LeftToRight;
    [SerializeField] private Vector2 characterSlotSize = new Vector2(80f, 80f);
    [SerializeField, Min(0f)] private float characterSpacing;
    [SerializeField, Min(0f)] private float lineSpacing = 20f;
    [SerializeField, Min(0)] private int columns;
    [SerializeField, Min(0)] private int rows;
    [SerializeField, Min(0f)] private float horizontalMargin = 20f;
    [SerializeField, Min(0f)] private float verticalMargin = 20f;
    [SerializeField] private bool includePunctuation = true;
    [SerializeField] private bool centerLayout = true;

    [Header("已验证文字排版")]
    [SerializeField] private List<CharacterLayout> characters = new List<CharacterLayout>();

    public string ArticleId => articleId;
    public Vector2 ContainerSize => containerSize;
    public Vector2 ContainerAnchoredPosition => containerAnchoredPosition;
    public Vector2 CenterOffset => centerOffset;
    public TMP_FontAsset Font => font;
    public float FontSize => fontSize;
    public Color TextColor => textColor;
    public EnterAnimation Animation => enterAnimation;
    public float AnimationDuration => animationDuration;
    public float InitialScale => initialScale;
    public IReadOnlyList<CharacterLayout> Characters => characters;
    public LayoutMode Mode => layoutMode;
    public ReadingDirection Direction => readingDirection;
    public Vector2 CharacterSlotSize => characterSlotSize;
    public float CharacterSpacing => characterSpacing;
    public float LineSpacing => lineSpacing;
    public int Columns => columns;
    public int Rows => rows;
    public float HorizontalMargin => horizontalMargin;
    public float VerticalMargin => verticalMargin;
    public bool IncludePunctuation => includePunctuation;
    public bool CenterLayout => centerLayout;

    public bool TryGetCharacterLayout(int articleIndex, out CharacterLayout layout)
    {
        if (characters != null)
        {
            for (int i = 0; i < characters.Count; i++)
            {
                CharacterLayout candidate = characters[i];
                if (candidate != null && candidate.articleIndex == articleIndex)
                {
                    layout = candidate;
                    return true;
                }
            }
        }

        layout = null;
        return false;
    }
}
