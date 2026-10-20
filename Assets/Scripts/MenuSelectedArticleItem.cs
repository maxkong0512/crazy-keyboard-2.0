using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 已选择文章列表中的单个条目。每个 articleId 在选择器中只出现一次。
/// </summary>
public sealed class MenuSelectedArticleItem : MonoBehaviour
{
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text authorText;
    [SerializeField] private Button removeButton;

    private string articleId;
    private Action<string> removeRequested;

    public string ArticleId => articleId;

    public void Bind(string id, string title, string author, Action<string> onRemoveRequested)
    {
        articleId = id ?? string.Empty;
        removeRequested = onRemoveRequested;
        ResolveReferences();

        if (titleText != null) titleText.text = string.IsNullOrWhiteSpace(title) ? articleId : title;
        if (authorText != null)
        {
            authorText.text = author ?? string.Empty;
            authorText.gameObject.SetActive(!string.IsNullOrWhiteSpace(author));
        }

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
        removeRequested?.Invoke(articleId);
    }
}
