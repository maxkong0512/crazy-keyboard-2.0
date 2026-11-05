using System.Text.Json.Serialization;

namespace CrazyKeyboard.Api.Dtos;

public sealed class ContentCatalogDocument
{
    public int CatalogVersion { get; set; }
    public List<ContentArticleMetadata> Articles { get; set; } = [];
    public List<ContentCollectionMetadata> Collections { get; set; } = [];
}

public sealed class ContentArticleMetadata
{
    public string ArticleId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string Dynasty { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
    public int ContentVersion { get; set; } = 1;
    public string ContentUrl { get; set; } = string.Empty;
    public string ContentHash { get; set; } = string.Empty;
    public long ContentSize { get; set; }
    public string Layout { get; set; } = string.Empty;
    public string AudioCatalogUrl { get; set; } = string.Empty;
    public string CoverImageUrl { get; set; } = string.Empty;
}

public sealed class ContentCollectionMetadata
{
    public string CollectionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string CoverImageUrl { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
    public int Difficulty { get; set; }
    public bool ShowInMenu { get; set; } = true;
    public int SortOrder { get; set; }
    public string MenuDisplayType { get; set; } = string.Empty;
    public int MenuSlot { get; set; }
    public int ContentVersion { get; set; } = 1;
    public int PracticeCount { get; set; } = 8;
    public string CollectionUrl { get; set; } = string.Empty;
    public List<string> ArticleIds { get; set; } = [];
}

public sealed class ContentCollectionDetailResponse
{
    public string CollectionId { get; set; } = string.Empty;
    public string Title { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string CoverImageUrl { get; set; } = string.Empty;
    public string Category { get; set; } = string.Empty;
    public List<string> Tags { get; set; } = [];
    public int Difficulty { get; set; }
    public int ContentVersion { get; set; } = 1;
    public int PracticeCount { get; set; } = 8;
    public List<string> ArticleIds { get; set; } = [];
    public List<ContentArticleMetadata> Articles { get; set; } = [];
}

public sealed class ContentCatalogResponse
{
    public int CatalogVersion { get; set; }
    public List<ContentArticleMetadata> Articles { get; set; } = [];
    public List<ContentCollectionMetadata> Collections { get; set; } = [];
}

public sealed class ContentArticleContentResponse
{
    public string ArticleId { get; set; } = string.Empty;
    public int ContentVersion { get; set; } = 1;
    public string Title { get; set; } = string.Empty;
    public string AuthorId { get; set; } = string.Empty;
    public string AuthorName { get; set; } = string.Empty;
    public string Dynasty { get; set; } = string.Empty;
    public string Layout { get; set; } = string.Empty;
    public string OriginalText { get; set; } = string.Empty;
    public object[] ContentUnits { get; set; } = [];
    public object[] Sentences { get; set; } = [];
    public string AudioCatalogUrl { get; set; } = string.Empty;
}
