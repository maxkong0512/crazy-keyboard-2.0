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
    [SerializeField, Min(0.1f)] private float doubleClickInterval = 0.3f;

    private MenuArticleCollectionDefinition collection;
    private MenuArticleCollectionSearchResult searchResult;
    private Action<MenuArticleCollectionDefinition> activate;
    private float lastClickTime = -10f;

    public MenuArticleCollectionDefinition Collection => collection;

    public void Bind(MenuArticleCollectionDefinition definition, Action<MenuArticleCollectionDefinition> onActivate)
    {
        collection = definition;
        searchResult = null;
        activate = onActivate;
        RefreshView();
        BindButton();
    }

    public void BindSearchResult(MenuArticleCollectionSearchResult result, Action<MenuArticleCollectionDefinition> onActivate)
    {
        collection = result == null || result.collection == null ? null : result.collection;
        searchResult = result;
        activate = onActivate;
        RefreshView();
        BindButton();
    }

    private void BindButton()
    {
        if (button == null) button = GetComponent<Button>();
        if (button == null) return;
        button.onClick.RemoveListener(HandleClick);
        button.onClick.AddListener(HandleClick);
        button.interactable = collection != null && !collection.isEmpty;
    }

    private void HandleClick()
    {
        if (collection == null || collection.isEmpty) return;
        float now = Time.unscaledTime;
        if (now - lastClickTime <= doubleClickInterval)
        {
            activate?.Invoke(collection);
            lastClickTime = -10f;
            return;
        }
        lastClickTime = now;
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
