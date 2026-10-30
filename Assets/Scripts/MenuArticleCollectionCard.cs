using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MenuArticleCollectionCard : MonoBehaviour
{
    [SerializeField] private Button button;
    [SerializeField] private Image coverImage;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text subtitleText;
    [SerializeField] private TMP_Text descriptionText;
    [SerializeField] private TMP_Text metadataText;
    [SerializeField] private TMP_Text matchedArticlesText;
    [SerializeField] private GameObject emptyState;
    [SerializeField] private bool verboseLogging = true;

    private MenuArticleCollectionDefinition collection;
    private MenuArticleCollectionSearchResult searchResult;
    private Action<MenuArticleCollectionDefinition> activate;

    public MenuArticleCollectionDefinition Collection => collection;

    public void Bind(MenuArticleCollectionDefinition definition, Action<MenuArticleCollectionDefinition> onActivate)
    {
        collection = definition;
        searchResult = null;
        activate = onActivate;
        Log("Bind。id=" + (collection == null ? "NULL" : collection.collectionId)
            + ", articleCount=" + (collection == null || collection.articleIds == null ? 0 : collection.articleIds.Count)
            + ", isEmpty=" + (collection == null || collection.isEmpty)
            + ", activate=" + (activate == null ? "NULL" : "OK"));
        RefreshView();
        BindButton();
    }

    public void BindSearchResult(MenuArticleCollectionSearchResult result, Action<MenuArticleCollectionDefinition> onActivate)
    {
        collection = result == null || result.collection == null ? null : result.collection;
        searchResult = result;
        activate = onActivate;
        Log("BindSearchResult。id=" + (collection == null ? "NULL" : collection.collectionId)
            + ", articleCount=" + (collection == null || collection.articleIds == null ? 0 : collection.articleIds.Count)
            + ", isEmpty=" + (collection == null || collection.isEmpty)
            + ", activate=" + (activate == null ? "NULL" : "OK"));
        RefreshView();
        BindButton();
    }

    private void BindButton()
    {
        if (button == null) button = GetComponent<Button>();
        if (button == null)
        {
            Debug.LogError("[CollectionCard] Button 为空。object=" + gameObject.name, this);
            return;
        }
        button.onClick.RemoveListener(HandleClick);
        button.onClick.AddListener(HandleClick);
        button.interactable = collection != null && !collection.isEmpty;
        Log("Button 监听绑定完成。object=" + gameObject.name + ", interactable=" + button.interactable);
    }

    private void HandleClick()
    {
        Log("点击 Card。id=" + (collection == null ? "NULL" : collection.collectionId)
            + ", articleCount=" + (collection == null || collection.articleIds == null ? 0 : collection.articleIds.Count)
            + ", isEmpty=" + (collection == null || collection.isEmpty)
            + ", activate=" + (activate == null ? "NULL" : "OK"));
        if (collection == null || collection.isEmpty)
        {
            Debug.LogWarning("[CollectionCard] 点击被忽略：集合为空", this);
            return;
        }
        activate?.Invoke(collection);
        Log("已调用 activate 回调。id=" + collection.collectionId);
    }

    private void Log(string message)
    {
        if (verboseLogging) Debug.Log("[CollectionCard] " + message, this);
    }

    private void RefreshView()
    {
        bool isEmpty = collection == null || collection.isEmpty;
        if (emptyState != null) emptyState.SetActive(isEmpty);
        if (titleText != null) titleText.text = isEmpty ? "暂无最近使用记录" : collection.title;
        if (subtitleText != null) subtitleText.text = isEmpty ? "完成一次练习后会显示在这里" : collection.subtitle;
        if (descriptionText != null) descriptionText.text = isEmpty ? string.Empty : collection.description;
        if (coverImage != null)
        {
            coverImage.sprite = isEmpty ? null : collection.coverSprite;
            coverImage.enabled = coverImage.sprite != null;
        }
        if (metadataText != null)
        {
            int count = collection == null || collection.articleIds == null ? 0 : collection.articleIds.Count;
            string category = collection == null ? string.Empty : collection.category;
            string difficulty = collection == null ? string.Empty : "难度 " + Mathf.Clamp(collection.difficulty, 1, 5);
            metadataText.text = isEmpty ? string.Empty : count + " 篇 · " + category + " · " + difficulty;
        }
        if (matchedArticlesText != null)
        {
            matchedArticlesText.text = searchResult == null || searchResult.matchedArticleIds == null || searchResult.matchedArticleIds.Count == 0
                ? string.Empty
                : "命中文章：" + string.Join("、", searchResult.matchedArticleIds);
        }
    }
}
