using System;
using System.Collections.Generic;
using UnityEngine;

public enum MenuArticleCollectionSource
{
    RecentUsed,
    LocalFixed,
    ServerFeatured,
    ServerRecommended,
    SearchResult
}

[Serializable]
public sealed class MenuArticleCollectionDefinition
{
    public string collectionId = string.Empty;
    public string title = string.Empty;
    public string subtitle = string.Empty;
    public string description = string.Empty;
    public Sprite coverSprite;
    public string category = string.Empty;
    public string coverImageId = string.Empty;
    public int difficulty = 1;
    public List<string> tags = new List<string>();
    public List<string> articleIds = new List<string>();
    public int practiceCount = 8;
    public MenuArticleCollectionSource source;
    public bool isEmpty;

    public MenuArticleCollectionDefinition Clone()
    {
        return new MenuArticleCollectionDefinition
        {
            collectionId = collectionId,
            title = title,
            subtitle = subtitle,
            description = description,
            coverSprite = coverSprite,
            category = category,
            coverImageId = coverImageId,
            difficulty = difficulty,
            tags = tags == null ? new List<string>() : new List<string>(tags),
            articleIds = articleIds == null ? new List<string>() : new List<string>(articleIds),
            practiceCount = practiceCount,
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
