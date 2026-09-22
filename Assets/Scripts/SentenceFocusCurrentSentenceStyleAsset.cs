using TMPro;
using UnityEngine;

[CreateAssetMenu(
    fileName = "SentenceFocusCurrentSentenceStyle",
    menuName = "Sentence Focus/Current Sentence Style")]
public sealed class SentenceFocusCurrentSentenceStyleAsset : ScriptableObject
{
    [Header("当前句文字样式")]
    [SerializeField] private TMP_FontAsset font;
    [SerializeField, Min(1f)] private float fontSize = 56f;
    [SerializeField] private float characterSpacing;
    [SerializeField] private float lineSpacing;
    [SerializeField] private TextAlignmentOptions alignment = TextAlignmentOptions.Center;
    [SerializeField] private Color textColor = Color.black;

    public TMP_FontAsset Font => font;
    public float FontSize => fontSize;
    public float CharacterSpacing => characterSpacing;
    public float LineSpacing => lineSpacing;
    public TextAlignmentOptions Alignment => alignment;
    public Color TextColor => textColor;
}
