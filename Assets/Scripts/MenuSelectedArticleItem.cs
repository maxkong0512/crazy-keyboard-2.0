using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 已选择文章列表中的单个独立条目。同一 articleId 可以出现多次。
/// </summary>
public sealed class MenuSelectedArticleItem : MonoBehaviour
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text authorText;
    [SerializeField] private TMP_Text practiceCountText;
    [SerializeField] private Button removeButton;

    private string entryId;
    private string articleId;
    private Action<string> removeRequested;

    public string ArticleId => articleId;

    public void Bind(string id, string title, string author, Action<string> onRemoveRequested)
    {
        Bind(Guid.NewGuid().ToString("N"), id, title, author, 8, onRemoveRequested);
    }

    public void Bind(string uniqueEntryId, string id, string title, string author, int practiceCount, Action<string> onRemoveRequested)
    {
        entryId = string.IsNullOrWhiteSpace(uniqueEntryId) ? Guid.NewGuid().ToString("N") : uniqueEntryId;
        articleId = id ?? string.Empty;
        removeRequested = onRemoveRequested;
        ResolveReferences();

        if (titleText != null) titleText.text = string.IsNullOrWhiteSpace(title) ? articleId : title;
        if (authorText != null)
        {
            authorText.text = author ?? string.Empty;
            authorText.gameObject.SetActive(!string.IsNullOrWhiteSpace(author));
        }
        if (practiceCountText != null) practiceCountText.text = "练习 " + Mathf.Clamp(practiceCount <= 0 ? 8 : practiceCount, 1, 24) + " 次";

        if (removeButton != null)
        {
            removeButton.onClick.RemoveListener(HandleRemoveClicked);
            removeButton.onClick.AddListener(HandleRemoveClicked);
        }
    }

    private void ResolveReferences()
    {
        if (titleText == null) titleText = GetComponentInChildren<TMP_Text>(true);
        if (removeButton == null) removeButton = GetComponentInChildren<Button>(true);
    }

    private void HandleRemoveClicked()
    {
        removeRequested?.Invoke(entryId);
    }
}
