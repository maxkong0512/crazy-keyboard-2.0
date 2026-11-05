using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class ForwardStrikeRemoteArticleMetadata
{
    public string articleId;
    public string title;
    public string authorName;
    public string dynasty;
    public string[] tags = new string[0];
    public int contentVersion = 1;
    public string contentUrl;
    public string contentHash;
    public int contentSize;
}

[Serializable]
public sealed class ForwardStrikeRemoteCollectionMetadata
{
    public string collectionId;
    public string title;
    public string description;
    public string coverImageUrl;
    public string category;
    public string[] tags = new string[0];
    public int difficulty = 1;
    public bool showInMenu = true;
    public int sortOrder;
    public string menuDisplayType = string.Empty;
    public int menuSlot;
    public int contentVersion = 1;
    public int practiceCount = 8;
    public string collectionUrl;
    public string[] articleIds = new string[0];
}

[Serializable]
public sealed class ForwardStrikeRemoteCatalogDocument
{
    public int catalogVersion = 1;
    public ForwardStrikeRemoteArticleMetadata[] articles = new ForwardStrikeRemoteArticleMetadata[0];
    public ForwardStrikeRemoteCollectionMetadata[] collections = new ForwardStrikeRemoteCollectionMetadata[0];
}
