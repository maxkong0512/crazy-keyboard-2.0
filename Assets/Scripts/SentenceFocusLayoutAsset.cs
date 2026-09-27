using System;
using TMPro;
using UnityEngine;

[CreateAssetMenu(
    fileName = "SentenceFocusLayout",
    menuName = "Sentence Focus/Layout")]
public sealed class SentenceFocusLayoutAsset : ScriptableObject
{
    [Serializable]
    public sealed class TextStyle
    {
        public TMP_FontAsset font;
        [Min(1f)] public float fontSize = 40f;
        public Color color = Color.white;
        public float characterSpacing;
        public float lineSpacing = 20f;
        public TextAlignmentOptions alignment = TextAlignmentOptions.Center;
    }

    public enum EnterAnimation
    {
        None,
        FadeIn,
        ScaleIn,
        FadeAndScaleIn
    }

    [Header("布局身份")]
    [SerializeField] private string layoutId = SentenceFocusArticleData.DefaultLayoutId;

    [Header("标题单行")]
    [SerializeField] private TextStyle titleStyle = new TextStyle
    {
        fontSize = 48f,
        alignment = TextAlignmentOptions.Center
    };

    [Header("作者单行")]
    [SerializeField] private TextStyle authorStyle = new TextStyle
    {
        fontSize = 30f,
        alignment = TextAlignmentOptions.Center
    };

    [Header("正文区域")]
    [SerializeField] private TextStyle bodyStyle = new TextStyle
    {
        fontSize = 40f,
        lineSpacing = 20f,
        alignment = TextAlignmentOptions.Center
    };

    [Header("历史正文排版")]
    [SerializeField, Min(0f)] private float sentenceSpacing = 20f;
    [SerializeField, Min(10f)] private float lineHeight = 10f;
    [SerializeField, Min(0f)] private float characterSpacing;
    [SerializeField] private bool includePunctuation = true;
    [SerializeField] private bool breakLineBySentence = true;

    [Header("历史字符动画")]
    [SerializeField] private EnterAnimation enterAnimation = EnterAnimation.FadeAndScaleIn;
    [SerializeField, Min(0f)] private float animationDuration = 0.24f;
    [SerializeField, Min(0f)] private float initialScale = 0.7f;

    public string LayoutId => string.IsNullOrWhiteSpace(layoutId) ? SentenceFocusArticleData.DefaultLayoutId : layoutId.Trim();
    public TextStyle TitleStyle => titleStyle;
    public TextStyle AuthorStyle => authorStyle;
    public TextStyle BodyStyle => bodyStyle;
    public float SentenceSpacing => sentenceSpacing;
    public float LineHeight => lineHeight;
    public float CharacterSpacing => characterSpacing;
    public bool IncludePunctuation => includePunctuation;
    public bool BreakLineBySentence => breakLineBySentence;
    public EnterAnimation Animation => enterAnimation;
    public float AnimationDuration => animationDuration;
    public float InitialScale => initialScale;
}
