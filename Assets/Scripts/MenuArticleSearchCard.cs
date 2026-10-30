using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 单篇文章搜索结果 Card。点击后只向 Menu 选择器追加一篇文章。
/// </summary>
public sealed class MenuArticleSearchCard : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image coverImage;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text authorText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private TMP_Text metadataText;
    [SerializeField] private TMP_Text matchedArticlesText;
    [SerializeField] private GameObject emptyState;
    [SerializeField] private bool verboseLogging = true;

    private MenuArticleCollectionDefinition article;
    private Action<string> activate;

    public string ArticleId => article == null ? string.Empty : article.articleIds != null && article.articleIds.Count > 0 ? article.articleIds[0] : article.collectionId;

    public void Bind(MenuArticleCollectionDefinition definition, Action<string> onActivate)
    {
        article = definition;
        activate = onActivate;
        ResolveReferences();
        RefreshView();
        BindButton();
        Log("Bind。articleId=" + ArticleId + ", title=" + (article == null ? "NULL" : article.title)
            + ", author=" + (article == null ? "NULL" : article.subtitle)
            + ", activate=" + (activate == null ? "NULL" : "OK"));
    }

    private void ResolveReferences()
    {
        if (button == null) button = GetComponentInChildren<Button>(true);
        TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
        if (titleText == null && texts.Length > 0) titleText = texts[0];
        if (authorText == null && texts.Length > 1) authorText = texts[1];
        if (subtitleText == null && texts.Length > 2) subtitleText = texts[2];
        if (metadataText == null && texts.Length > 3) metadataText = texts[3];
    }

    private void BindButton()
    {
        if (button == null)
        {
            Debug.LogError("[ArticleSearchCard] Button 为空。object=" + gameObject.name, this);
            return;
        }
        button.onClick.RemoveListener(HandleClick);
        button.onClick.AddListener(HandleClick);
        button.interactable = article != null && !string.IsNullOrWhiteSpace(ArticleId);
        Log("Button 监听绑定完成。interactable=" + button.interactable);
    }

    private void HandleClick()
    {
        Log("点击单篇文章 Card。articleId=" + ArticleId + ", activate=" + (activate == null ? "NULL" : "OK"));
        if (article == null || string.IsNullOrWhiteSpace(ArticleId))
        {
            Debug.LogWarning("[ArticleSearchCard] 点击被忽略：文章数据为空", this);
            return;
        }
        activate?.Invoke(ArticleId);
    }

    private void RefreshView()
    {
        bool isEmpty = article == null || string.IsNullOrWhiteSpace(ArticleId);
        if (emptyState != null) emptyState.SetActive(isEmpty);
        if (coverImage != null)
        {
            coverImage.sprite = null;
            coverImage.enabled = false;
        }
        if (titleText != null) titleText.text = isEmpty ? "暂无文章" : article.title;
        if (authorText != null) authorText.text = isEmpty ? string.Empty : article.subtitle;
        if (subtitleText != null) subtitleText.text = string.Empty;
        if (descriptionText != null) descriptionText.text = isEmpty ? string.Empty : article.description;
        if (metadataText != null) metadataText.text = isEmpty ? string.Empty : article.category;
        if (matchedArticlesText != null) matchedArticlesText.text = string.Empty;
    }

    private void Log(string message)
    {
        if (verboseLogging) Debug.Log("[ArticleSearchCard] " + message, this);
    }
}
