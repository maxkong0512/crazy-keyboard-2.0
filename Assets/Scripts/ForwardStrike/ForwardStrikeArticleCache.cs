using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

public sealed class ForwardStrikeArticleCache : MonoBehaviour
{
    public static ForwardStrikeArticleCache Instance { get; private set; }
    [SerializeField] private string cacheFolderName = "ForwardStrike/articles";
    private readonly Dictionary<string, SentenceFocusArticleData> loaded = new Dictionary<string, SentenceFocusArticleData>(StringComparer.Ordinal);

    private string CacheRoot => Path.Combine(Application.persistentDataPath, cacheFolderName);

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        Directory.CreateDirectory(CacheRoot);
    }

    public IEnumerator PrepareArticles(
        IReadOnlyList<ForwardStrikeRemoteArticleMetadata> metadata,
        IReadOnlyList<string> articleIds,
        Action<List<SentenceFocusArticleData>, string> completed)
    {
        List<SentenceFocusArticleData> result = new List<SentenceFocusArticleData>();
        if (articleIds == null || metadata == null)
        {
            completed?.Invoke(result, "文章目录为空");
            yield break;
        }

        for (int i = 0; i < articleIds.Count; i++)
        {
            string id = articleIds[i];
            ForwardStrikeRemoteArticleMetadata item = FindMetadata(metadata, id);
            if (item == null) { completed?.Invoke(result, "目录中找不到文章：" + id); yield break; }
            string json = null;
            yield return LoadOrDownload(item, value => json = value);
            if (string.IsNullOrEmpty(json)) { completed?.Invoke(result, "文章下载失败：" + id); yield break; }
            SentenceFocusArticleData data;
            string error;
            if (!TryCreateRuntimeArticle(json, out data, out error))
            {
                completed?.Invoke(result, id + " 解析失败：" + error);
                yield break;
            }
            loaded[id] = data;
            result.Add(data);
        }
        completed?.Invoke(result, string.Empty);
    }

    public bool TryGetLoaded(string articleId, out SentenceFocusArticleData data) => loaded.TryGetValue(articleId, out data);

    private IEnumerator LoadOrDownload(ForwardStrikeRemoteArticleMetadata item, Action<string> completed)
    {
        string path = Path.Combine(CacheRoot, Sanitize(item.articleId) + ".json");
        if (File.Exists(path))
        {
            completed(File.ReadAllText(path));
            yield break;
        }

        string url = item.contentUrl;
        if (string.IsNullOrWhiteSpace(url))
        {
            completed(string.Empty);
            yield break;
        }
        if (!url.Contains("://"))
        {
            url = Path.Combine(Application.streamingAssetsPath, url).Replace("\\", "/");
            if (!url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) url = "file://" + url;
        }
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            string token = ForwardStrikeAuthSessionStore.AccessToken;
            if (!string.IsNullOrWhiteSpace(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
            yield return request.SendWebRequest();
            if (request.responseCode == 403 && request.downloadHandler != null &&
                request.downloadHandler.text.IndexOf("subscription_required", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                ForwardStrikeAuthSessionStore.HandleSubscriptionRejected("文章正文");
                completed(string.Empty);
                yield break;
            }
            if (request.result != UnityWebRequest.Result.Success)
            {
                completed(string.Empty);
                yield break;
            }
            Directory.CreateDirectory(CacheRoot);
            File.WriteAllText(path, request.downloadHandler.text);
            completed(request.downloadHandler.text);
        }
    }

    private static ForwardStrikeRemoteArticleMetadata FindMetadata(IReadOnlyList<ForwardStrikeRemoteArticleMetadata> list, string id)
    {
        for (int i = 0; i < list.Count; i++)
            if (list[i] != null && string.Equals(list[i].articleId, id, StringComparison.Ordinal)) return list[i];
        return null;
    }

    private static bool TryCreateRuntimeArticle(string json, out SentenceFocusArticleData data, out string error)
    {
        data = null;
        error = string.Empty;
        try
        {
            ForwardStrikeRuntimeArticleDocument document = JsonUtility.FromJson<ForwardStrikeRuntimeArticleDocument>(json);
            if (document == null || string.IsNullOrWhiteSpace(document.articleId)) { error = "缺少 articleId"; return false; }
            data = ScriptableObject.CreateInstance<SentenceFocusArticleData>();
            data.InitializeRuntime(document.articleId, document.title, document.authorName, document.dynasty, document.layout, document.originalText, document.contentUnits, document.sentences);
            return true;
        }
        catch (Exception exception) { error = exception.Message; return false; }
    }

    private static string Sanitize(string value) => string.IsNullOrWhiteSpace(value) ? "article" : value.Replace("/", "_").Replace("\\", "_");
}

[Serializable]
public sealed class ForwardStrikeRuntimeArticleUnit
{
    public string text;
    public string standardPinyin;
    public bool isTypeable = true;
    public int articleIndex;
}

[Serializable]
public sealed class ForwardStrikeRuntimeSentenceRange
{
    public int startArticleIndex;
    public int endArticleIndex;
    public string text;
}

[Serializable]
public sealed class ForwardStrikeRuntimeArticleDocument
{
    public string articleId;
    public string title;
    public string authorName;
    public string dynasty;
    public string layout = SentenceFocusArticleData.DefaultLayoutId;
    public string originalText;
    public List<ForwardStrikeRuntimeArticleUnit> contentUnits = new List<ForwardStrikeRuntimeArticleUnit>();
    public List<ForwardStrikeRuntimeSentenceRange> sentences = new List<ForwardStrikeRuntimeSentenceRange>();
}
