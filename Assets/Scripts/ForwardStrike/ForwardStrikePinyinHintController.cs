using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class ForwardStrikePinyinHintController : MonoBehaviour
{
    [Header("显示控制")]
    [SerializeField] private bool showPinyinByDefault;
    [SerializeField] private Key togglePinyinKey = Key.F2;

    [Header("拼音样式")]
    [SerializeField] private TMP_FontAsset pinyinFont;
    [SerializeField, Min(1f)] private float pinyinFontSize = 18f;
    [SerializeField] private Color pinyinColor = Color.white;
    [SerializeField, Min(0f)] private float pinyinVerticalGap = 6f;

    private readonly Dictionary<int, TMP_Text> hintsByArticleIndex = new Dictionary<int, TMP_Text>();
    private bool pinyinVisible;

    public bool IsPinyinVisible => pinyinVisible;

    private void Awake()
    {
        pinyinVisible = showPinyinByDefault;
    }

    private void Update()
    {
        if (Keyboard.current != null && Keyboard.current[togglePinyinKey].wasPressedThisFrame)
        {
            TogglePinyin();
        }
    }

    public void CreateHint(RectTransform character, string pinyin, int articleIndex)
    {
        if (character == null || string.IsNullOrWhiteSpace(pinyin))
        {
            return;
        }

        RemoveHint(articleIndex);

        GameObject hintObject = new GameObject(
            "ForwardStrikePinyin_" + articleIndex,
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        hintObject.transform.SetParent(character, false);

        TextMeshProUGUI hint = hintObject.GetComponent<TextMeshProUGUI>();
        hint.font = pinyinFont != null ? pinyinFont : TMP_Settings.defaultFontAsset;
        hint.fontSize = pinyinFontSize;
        hint.color = pinyinColor;
        hint.alignment = TextAlignmentOptions.Center;
        hint.textWrappingMode = TextWrappingModes.NoWrap;
        hint.overflowMode = TextOverflowModes.Overflow;
        hint.raycastTarget = false;
        hint.text = pinyin.Trim();
        hint.ForceMeshUpdate();

        RectTransform hintRect = hint.rectTransform;
        float hintHeight = Mathf.Max(1f, pinyinFontSize * 1.25f);
        float characterWidth = Mathf.Max(1f, character.rect.width);
        float hintWidth = Mathf.Max(characterWidth, hint.preferredWidth);
        hintRect.anchorMin = new Vector2(0.5f, 0.5f);
        hintRect.anchorMax = new Vector2(0.5f, 0.5f);
        hintRect.pivot = new Vector2(0.5f, 0.5f);
        hintRect.sizeDelta = new Vector2(hintWidth, hintHeight);
        hintRect.anchoredPosition = new Vector2(
            0f,
            character.rect.height * 0.5f + pinyinVerticalGap + hintHeight * 0.5f);
        hintObject.SetActive(pinyinVisible);
        hintsByArticleIndex[articleIndex] = hint;
    }

    public void SetPinyinVisible(bool visible)
    {
        pinyinVisible = visible;
        foreach (TMP_Text hint in hintsByArticleIndex.Values)
        {
            if (hint != null)
            {
                hint.gameObject.SetActive(visible);
            }
        }
    }

    public void TogglePinyin()
    {
        SetPinyinVisible(!pinyinVisible);
    }

    public void ClearHints()
    {
        foreach (TMP_Text hint in hintsByArticleIndex.Values)
        {
            if (hint != null)
            {
                Destroy(hint.gameObject);
            }
        }
        hintsByArticleIndex.Clear();
    }

    private void RemoveHint(int articleIndex)
    {
        if (hintsByArticleIndex.TryGetValue(articleIndex, out TMP_Text existing) && existing != null)
        {
            Destroy(existing.gameObject);
        }
        hintsByArticleIndex.Remove(articleIndex);
    }
}
