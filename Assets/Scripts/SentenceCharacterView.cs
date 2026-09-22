using TMPro;
using UnityEngine;

/// <summary>
/// 当前句显示模式中的单个字符视图。
/// CharacterSlot 负责稳定位置，CharacterVisual/TMP_Text 负责文字外观。
/// </summary>
[DisallowMultipleComponent]
public sealed class SentenceCharacterView : MonoBehaviour
{
    [Header("文章身份")]
    [SerializeField] private int articleIndex;

    [Header("显示引用")]
    [SerializeField] private TMP_Text textView;
    [SerializeField] private RectTransform characterVisual;
    [SerializeField] private CharacterHitEffect hitEffect;

    private RectTransform _slotRectTransform;

    public int ArticleIndex => articleIndex;
    public RectTransform SlotRectTransform => _slotRectTransform;
    public RectTransform CharacterVisual => characterVisual;
    public TMP_Text TextView => textView;
    public CharacterHitEffect HitEffect => hitEffect;

    private void Awake()
    {
        _slotRectTransform = GetComponent<RectTransform>();

        if (characterVisual == null && transform.childCount > 0)
        {
            characterVisual = transform.GetChild(0) as RectTransform;
        }

        if (textView == null && characterVisual != null)
        {
            textView = characterVisual.GetComponent<TMP_Text>();
        }

        if (hitEffect == null && characterVisual != null)
        {
            hitEffect = characterVisual.GetComponent<CharacterHitEffect>();
        }
    }

    public void Configure(int newArticleIndex, string characterText)
    {
        articleIndex = newArticleIndex;

        if (textView != null)
        {
            textView.text = characterText ?? string.Empty;
        }
    }

    public void SetArticleIndex(int newArticleIndex)
    {
        articleIndex = newArticleIndex;
    }

    public void SetText(string characterText)
    {
        if (textView != null)
        {
            textView.text = characterText ?? string.Empty;
        }
    }
}
