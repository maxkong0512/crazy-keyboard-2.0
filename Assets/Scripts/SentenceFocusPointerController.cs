using System.Collections.Generic;
using UnityEngine;

public sealed class SentenceFocusPointerController : MonoBehaviour
{
    [SerializeField] private SentenceFocusCurrentSentenceController currentSentenceController;
    [SerializeField] private RectTransform pointer;
    [SerializeField] private Vector2 offset;
    [SerializeField] private bool bindOnStart = true;

    private readonly HashSet<int> _verifiedIndices = new HashSet<int>();

    private void OnEnable()
    {
        if (currentSentenceController != null)
        {
            currentSentenceController.SentenceLoaded += HandleSentenceLoaded;
        }
    }

    private void OnDisable()
    {
        if (currentSentenceController != null)
        {
            currentSentenceController.SentenceLoaded -= HandleSentenceLoaded;
        }
    }

    private void Start()
    {
        if (bindOnStart)
        {
            BindFirstUnverified();
        }
    }

    private void HandleSentenceLoaded(int sentenceIndex)
    {
        _verifiedIndices.Clear();
        BindFirstUnverified();
    }

    public void SetVisible(bool visible)
    {
        if (pointer != null)
        {
            pointer.gameObject.SetActive(visible);
        }
    }

    public void MarkVerified(int articleIndex)
    {
        _verifiedIndices.Add(articleIndex);
        BindFirstUnverified();
    }

    public void ResetForSentence()
    {
        _verifiedIndices.Clear();
        BindFirstUnverified();
    }

    public void BindFirstUnverified()
    {
        if (currentSentenceController == null || pointer == null)
        {
            return;
        }

        SentenceFocusContentUnit unit = currentSentenceController.GetFirstUnverifiedUnit(_verifiedIndices);
        if (unit == null || !currentSentenceController.TryGetCharacter(unit.articleIndex, out RectTransform character))
        {
            pointer.gameObject.SetActive(false);
            return;
        }

        pointer.gameObject.SetActive(true);
        pointer.SetParent(character.parent, false);

        // Pointer 原来是全屏 Stretch 对象；重新挂到 Sentence 后必须切换到字符同一坐标系。
        pointer.anchorMin = new Vector2(0.5f, 0.5f);
        pointer.anchorMax = new Vector2(0.5f, 0.5f);
        pointer.pivot = new Vector2(0.5f, 0.5f);
        pointer.localScale = Vector3.one;
        pointer.sizeDelta = character.rect.size;
        pointer.SetSiblingIndex(character.GetSiblingIndex() + 1);
        pointer.anchoredPosition = character.anchoredPosition + offset;
    }
}
