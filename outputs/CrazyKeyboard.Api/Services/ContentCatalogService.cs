using System.Text.Json;
using CrazyKeyboard.Api.Dtos;

namespace CrazyKeyboard.Api.Services;

public sealed class ContentCatalogService
{
    private readonly IConfiguration configuration;
    private readonly JsonSerializerOptions jsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    public ContentCatalogService(IConfiguration configuration)
    {
        this.configuration = configuration;
    }

    private string ContentRoot => configuration["Content:RootPath"]
        ?? Path.Combine(AppContext.BaseDirectory, "content");

    private string CatalogPath => configuration["Content:CatalogPath"]
        ?? Path.Combine(ContentRoot, "catalog.json");

    private string ArticlesPath => configuration["Content:ArticlesPath"]
        ?? Path.Combine(ContentRoot, "articles");

    private string CollectionsPath => configuration["Content:CollectionsPath"]
        ?? Path.Combine(ContentRoot, "collections");

    private string AudioPath => configuration["Content:AudioPath"]
        ?? Path.Combine(ContentRoot, "audio");

    private string MenuBackgroundsPath => configuration["Content:MenuBackgroundsPath"]
        ?? Path.Combine(ContentRoot, "menu-backgrounds");

    public string MenuBackgroundsDirectory => MenuBackgroundsPath;

    public async Task<ContentCatalogDocument> LoadCatalogAsync(CancellationToken cancellationToken = default)
    {
        if (!File.Exists(CatalogPath))
            throw new FileNotFoundException("Content catalog was not found.", CatalogPath);

        await using FileStream stream = File.OpenRead(CatalogPath);
        return await JsonSerializer.DeserializeAsync<ContentCatalogDocument>(stream, jsonOptions, cancellationToken)
            ?? new ContentCatalogDocument();
    }

    public async Task<ContentCollectionMetadata?> LoadCollectionAsync(
        string collectionId,
        CancellationToken cancellationToken = default)
    {
        string filePath = SafeJsonPath(CollectionsPath, collectionId);
        if (filePath == null || !File.Exists(filePath)) return null;

        await using FileStream stream = File.OpenRead(filePath);
        return await JsonSerializer.DeserializeAsync<ContentCollectionMetadata>(stream, jsonOptions, cancellationToken);
    }

    public async Task<ContentArticleContentResponse?> LoadArticleContentAsync(
        string articleId,
        CancellationToken cancellationToken = default)
    {
        string filePath = SafeJsonPath(ArticlesPath, articleId);
        if (filePath == null || !File.Exists(filePath)) return null;

        await using FileStream stream = File.OpenRead(filePath);
        using JsonDocument document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        JsonElement root = document.RootElement;

        return new ContentArticleContentResponse
        {
            ArticleId = GetString(root, "articleId", articleId),
            ContentVersion = GetInt(root, "contentVersion", 1),
            Title = GetString(root, "title"),
            AuthorId = GetString(root, "authorId"),
            AuthorName = GetString(root, "authorName"),
            Dynasty = GetString(root, "dynasty"),
            Layout = GetString(root, "layout"),
            OriginalText = GetString(root, "originalText"),
            ContentUnits = GetArray(root, "contentUnits"),
            Sentences = GetArray(root, "sentences"),
            AudioCatalogUrl = $"/api/v1/articles/{Uri.EscapeDataString(articleId)}/audio/catalog"
        };
    }

    public string? ResolveAudioFilePath(string articleId, string relativePath)
    {
        if (string.IsNullOrWhiteSpace(articleId) || string.IsNullOrWhiteSpace(relativePath)) return null;
        if (articleId.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return null;

        string audioRoot = Path.GetFullPath(AudioPath);
        string candidate = Path.GetFullPath(Path.Combine(audioRoot, articleId, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        if (!candidate.StartsWith(audioRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(candidate) ? candidate : null;
    }

    public string? ResolveMenuBackgroundPath(string fileName)
    {
        if (string.IsNullOrWhiteSpace(fileName) || fileName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        string root = Path.GetFullPath(MenuBackgroundsPath);
        string candidate = Path.GetFullPath(Path.Combine(root, fileName));
        if (!candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) return null;
        return File.Exists(candidate) ? candidate : null;
    }

    public static ContentArticleMetadata? FindArticle(ContentCatalogDocument catalog, string articleId)
    {
        return catalog.Articles.FirstOrDefault(x =>
            string.Equals(x.ArticleId, articleId, StringComparison.OrdinalIgnoreCase));
    }

    public static ContentCollectionMetadata? FindCollection(ContentCatalogDocument catalog, string collectionId)
    {
        return catalog.Collections.FirstOrDefault(x =>
            string.Equals(x.CollectionId, collectionId, StringComparison.OrdinalIgnoreCase));
    }

    private static string? SafeJsonPath(string root, string id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            return null;
        string fileName = id.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? id : id + ".json";
        string fullRoot = Path.GetFullPath(root);
        string fullPath = Path.GetFullPath(Path.Combine(fullRoot, fileName));
        return fullPath.StartsWith(fullRoot + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
            ? fullPath : null;
    }

    private static string GetString(JsonElement root, string property, string fallback = "") =>
        root.TryGetProperty(property, out JsonElement value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? fallback : fallback;

    private static int GetInt(JsonElement root, string property, int fallback) =>
        root.TryGetProperty(property, out JsonElement value) && value.TryGetInt32(out int result)
            ? result : fallback;

    private static object[] GetArray(JsonElement root, string property)
    {
        if (!root.TryGetProperty(property, out JsonElement value) || value.ValueKind != JsonValueKind.Array)
            return [];
        return value.EnumerateArray().Select(item => (object)item.Clone()).ToArray();
    }
}
