using System;
using System.Collections.Generic;
using UnityEngine;

public enum MenuArticleCollectionSource
{
    RecentUsed,
    LocalFixed,
    ServerRecommended,
    SearchResult
}

[Serializable]
public sealed class MenuArticleCollectionDefinition
{
    public string collectionId = string.Empty;
    public string title = string.Empty;
    public string subtitle = string.Empty;
    public string category = string.Empty;
    public string coverImageId = string.Empty;
    public List<string> articleIds = new List<string>();
    public MenuArticleCollectionSource source;
    public bool isEmpty;

    public MenuArticleCollectionDefinition Clone()
    {
        return new MenuArticleCollectionDefinition
        {
            collectionId = collectionId,
            title = title,
            subtitle = subtitle,
            category = category,
            coverImageId = coverImageId,
            articleIds = articleIds == null ? new List<string>() : new List<string>(articleIds),
            source = source,
            isEmpty = isEmpty
        };
    }
}

[Serializable]
public sealed class MenuArticleCollectionSearchResult
{
    public MenuArticleCollectionDefinition collection;
    public List<string> matchedArticleIds = new List<string>();
}
