using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

public enum ForwardStrikeCatalogSourceMode
{
    LocalStreamingAssets,
    RemoteServer
}

public sealed class ForwardStrikeRemoteCatalogService : MonoBehaviour
{
    [Header("数据来源")]
    [SerializeField] private ForwardStrikeCatalogSourceMode sourceMode = ForwardStrikeCatalogSourceMode.LocalStreamingAssets;
    [SerializeField] private string apiBaseUrl;
    [SerializeField] private string catalogPath = "ForwardStrike/catalog.json";
    [SerializeField] private string apiMenuCollectionsPath = "/api/v1/menu/collections";
    [SerializeField] private string apiArticleSearchPath = "/api/v1/search/articles";
    [SerializeField] private string apiCollectionSearchPath = "/api/v1/search/collections";
    [SerializeField] private string apiArticleMetadataPath = "/api/v1/articles/metadata";
    [SerializeField] private string authorizationToken;
    [SerializeField] private bool verboseLogging = true;

    public ForwardStrikeCatalogSourceMode SourceMode => sourceMode;
    public ForwardStrikeRemoteCatalogDocument Current { get; private set; }

    public void SetAuthorizationToken(string token)
    {
        authorizationToken = token ?? string.Empty;
    }

    public void ConfigureRemoteServer(string baseUrl)
    {
        sourceMode = ForwardStrikeCatalogSourceMode.RemoteServer;
        apiBaseUrl = baseUrl == null ? string.Empty : baseUrl.Trim();
        Log("已配置 RemoteServer。apiBaseUrl=" + apiBaseUrl);
    }

    public IEnumerator LoadMenuCollections(Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        if (sourceMode == ForwardStrikeCatalogSourceMode.LocalStreamingAssets)
        {
            yield return LoadCatalog(completed);
            yield break;
        }

        yield return RequestDocument(BuildApiUrl(apiMenuCollectionsPath), "LoadMenuCollections", (value, error) =>
        {
            if (value != null) Current = value;
            completed?.Invoke(value, error);
        });
    }

    public IEnumerator SearchArticles(string query, Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        if (sourceMode == ForwardStrikeCatalogSourceMode.LocalStreamingAssets)
        {
            ForwardStrikeRemoteCatalogDocument catalog = null;
            string loadError = string.Empty;
            yield return LoadCatalog((value, error) => { catalog = value; loadError = error; });
            if (catalog == null)
            {
                completed?.Invoke(null, loadError);
                yield break;
            }

            List<ForwardStrikeRemoteArticleMetadata> matches = new List<ForwardStrikeRemoteArticleMetadata>();
            if (catalog.articles != null)
            {
                for (int i = 0; i < catalog.articles.Length; i++)
                {
                    ForwardStrikeRemoteArticleMetadata article = catalog.articles[i];
                    if (article != null && MatchesArticle(article, query)) matches.Add(article);
                }
            }
            completed?.Invoke(new ForwardStrikeRemoteCatalogDocument { catalogVersion = catalog.catalogVersion, articles = matches.ToArray() }, string.Empty);
            yield break;
        }

        string url = BuildApiUrl(apiArticleSearchPath) + "?q=" + UnityWebRequest.EscapeURL(query ?? string.Empty);
        yield return RequestDocument(url, "SearchArticles", completed);
    }

    public IEnumerator SearchCollections(string query, Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        if (sourceMode == ForwardStrikeCatalogSourceMode.LocalStreamingAssets)
        {
            ForwardStrikeRemoteCatalogDocument catalog = null;
            string loadError = string.Empty;
            yield return LoadCatalog((value, error) => { catalog = value; loadError = error; });
            if (catalog == null)
            {
                completed?.Invoke(null, loadError);
                yield break;
            }

            List<ForwardStrikeRemoteCollectionMetadata> matches = new List<ForwardStrikeRemoteCollectionMetadata>();
            if (catalog.collections != null)
            {
                for (int i = 0; i < catalog.collections.Length; i++)
                {
                    ForwardStrikeRemoteCollectionMetadata collection = catalog.collections[i];
                    if (collection != null && MatchesCollection(collection, query)) matches.Add(collection);
                }
            }
            completed?.Invoke(new ForwardStrikeRemoteCatalogDocument { catalogVersion = catalog.catalogVersion, collections = matches.ToArray() }, string.Empty);
            yield break;
        }

        string url = BuildApiUrl(apiCollectionSearchPath) + "?q=" + UnityWebRequest.EscapeURL(query ?? string.Empty);
        yield return RequestDocument(url, "SearchCollections", completed);
    }

    public IEnumerator LoadArticleMetadata(IReadOnlyList<string> articleIds, Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        if (articleIds == null || articleIds.Count == 0)
        {
            completed?.Invoke(null, "选中文章为空");
            yield break;
        }

        if (sourceMode == ForwardStrikeCatalogSourceMode.LocalStreamingAssets)
        {
            ForwardStrikeRemoteCatalogDocument catalog = null;
            string loadError = string.Empty;
            yield return LoadCatalog((value, error) => { catalog = value; loadError = error; });
            if (catalog == null)
            {
                completed?.Invoke(null, loadError);
                yield break;
            }

            List<ForwardStrikeRemoteArticleMetadata> matches = new List<ForwardStrikeRemoteArticleMetadata>();
            for (int i = 0; i < articleIds.Count; i++)
            {
                ForwardStrikeRemoteArticleMetadata match = FindArticle(catalog.articles, articleIds[i]);
                if (match != null) matches.Add(match);
            }
            completed?.Invoke(new ForwardStrikeRemoteCatalogDocument { catalogVersion = catalog.catalogVersion, articles = matches.ToArray() }, string.Empty);
            yield break;
        }

        string joinedIds = string.Join(",", ToArray(articleIds));
        string url = BuildApiUrl(apiArticleMetadataPath) + "?ids=" + UnityWebRequest.EscapeURL(joinedIds);
        yield return RequestDocument(url, "LoadArticleMetadata", completed);
    }

    public IEnumerator LoadCatalog(Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        string url = catalogPath;
        if (!url.Contains("://"))
        {
            url = Path.Combine(Application.streamingAssetsPath, catalogPath).Replace("\\", "/");
            if (!url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) url = "file://" + url;
        }
        yield return RequestDocument(url, "LoadCatalog", (value, error) =>
        {
            if (value != null) Current = value;
            completed?.Invoke(value, error);
        });
    }

    public IEnumerator LoadCollection(string collectionUrl, Action<ForwardStrikeRemoteCollectionMetadata, string> completed)
    {
        string url = collectionUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            completed?.Invoke(null, "集合详情地址为空");
            yield break;
        }
        if (sourceMode == ForwardStrikeCatalogSourceMode.RemoteServer && !url.Contains("://"))
        {
            url = BuildApiUrl(url);
        }
        else if (!url.Contains("://"))
        {
            url = Path.Combine(Application.streamingAssetsPath, url).Replace("\\", "/");
            if (!url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) url = "file://" + url;
        }

        ForwardStrikeRemoteCollectionMetadata result = null;
        string error = string.Empty;
        yield return RequestText(url, "LoadCollection", (json, message) =>
        {
            error = message;
            if (!string.IsNullOrEmpty(json))
            {
                try { result = JsonUtility.FromJson<ForwardStrikeRemoteCollectionMetadata>(json); }
                catch (Exception exception) { error = "解析集合详情失败：" + exception.Message; }
            }
        });
        completed?.Invoke(result, result == null ? (string.IsNullOrEmpty(error) ? "集合详情为空" : error) : string.Empty);
    }

    private IEnumerator RequestDocument(string url, string operation, Action<ForwardStrikeRemoteCatalogDocument, string> completed)
    {
        ForwardStrikeRemoteCatalogDocument document = null;
        string error = string.Empty;
        yield return RequestText(url, operation, (json, message) =>
        {
            error = message;
            if (!string.IsNullOrEmpty(json))
            {
                try
                {
                    document = JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(json);
                    NormalizeRemoteUrls(document);
                }
                catch (Exception exception) { error = "解析" + operation + "响应失败：" + exception.Message; }
            }
        });
        if (document == null && string.IsNullOrEmpty(error)) error = operation + "响应为空";
        completed?.Invoke(document, error);
    }

    private IEnumerator RequestText(string url, string operation, Action<string, string> completed)
    {
        Log(operation + " 请求 URL：" + url);
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            if (!string.IsNullOrWhiteSpace(authorizationToken)) request.SetRequestHeader("Authorization", "Bearer " + authorizationToken);
            yield return request.SendWebRequest();
            if (request.responseCode == 403 && request.downloadHandler != null &&
                request.downloadHandler.text.IndexOf("subscription_required", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ForwardStrikeAuthSessionStore.HandleSubscriptionRejected(operation);
                completed?.Invoke(null, operation + "订阅无效");
                yield break;
            }
            if (request.result != UnityWebRequest.Result.Success)
            {
                LogWarning(operation + " 请求失败：" + request.error);
                completed?.Invoke(null, operation + "请求失败：" + request.error);
                yield break;
            }
            string text = request.downloadHandler == null ? string.Empty : request.downloadHandler.text;
            Log(operation + " 请求成功，响应长度=" + text.Length);
            completed?.Invoke(text, string.Empty);
        }
    }

    private string BuildApiUrl(string path)
    {
        if (string.IsNullOrWhiteSpace(apiBaseUrl)) return path ?? string.Empty;
        return apiBaseUrl.TrimEnd('/') + "/" + (path ?? string.Empty).TrimStart('/');
    }

    private void NormalizeRemoteUrls(ForwardStrikeRemoteCatalogDocument document)
    {
        if (document == null || sourceMode != ForwardStrikeCatalogSourceMode.RemoteServer) return;
        if (document.articles != null)
        {
            for (int i = 0; i < document.articles.Length; i++)
            {
                ForwardStrikeRemoteArticleMetadata article = document.articles[i];
                if (article != null && !string.IsNullOrWhiteSpace(article.contentUrl) && !article.contentUrl.Contains("://"))
                {
                    article.contentUrl = BuildApiUrl(article.contentUrl);
                }
            }
        }
        if (document.collections != null)
        {
            for (int i = 0; i < document.collections.Length; i++)
            {
                ForwardStrikeRemoteCollectionMetadata collection = document.collections[i];
                if (collection != null && !string.IsNullOrWhiteSpace(collection.collectionUrl) && !collection.collectionUrl.Contains("://"))
                {
                    collection.collectionUrl = BuildApiUrl(collection.collectionUrl);
                }
            }
        }
    }

    private static ForwardStrikeRemoteArticleMetadata FindArticle(ForwardStrikeRemoteArticleMetadata[] articles, string articleId)
    {
        if (articles == null) return null;
        for (int i = 0; i < articles.Length; i++)
            if (articles[i] != null && string.Equals(articles[i].articleId, articleId, StringComparison.Ordinal)) return articles[i];
        return null;
    }

    private static bool MatchesArticle(ForwardStrikeRemoteArticleMetadata article, string query)
    {
        return Contains(article.articleId, query) || Contains(article.title, query) || Contains(article.authorName, query) || Contains(article.dynasty, query) || ContainsAny(article.tags, query);
    }

    private static bool MatchesCollection(ForwardStrikeRemoteCollectionMetadata collection, string query)
    {
        return Contains(collection.collectionId, query) || Contains(collection.title, query) || Contains(collection.description, query) || Contains(collection.category, query) || ContainsAny(collection.tags, query);
    }

    private static bool Contains(string value, string query) => !string.IsNullOrEmpty(value) && !string.IsNullOrEmpty(query) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;

    private static bool ContainsAny(string[] values, string query)
    {
        if (values == null) return false;
        for (int i = 0; i < values.Length; i++) if (Contains(values[i], query)) return true;
        return false;
    }

    private static string[] ToArray(IReadOnlyList<string> values)
    {
        string[] result = new string[values.Count];
        for (int i = 0; i < values.Count; i++) result[i] = values[i] ?? string.Empty;
        return result;
    }

    private void Log(string message)
    {
        if (verboseLogging) Debug.Log("[RemoteCatalog] " + message, this);
    }

    private void LogWarning(string message)
    {
        Debug.LogWarning("[RemoteCatalog] " + message, this);
    }
}
