using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

[Serializable]
public sealed class ForwardStrikeTypingStatisticsData
{
    public long totalTypedCharacters;
    public long totalCompletedArticles;
    public int avatarLevel;
    public string avatarKey;
    public string updatedAt;
}

/// <summary>
/// 用户打字统计服务器服务。统计接口要求 JWT 和有效订阅，不支持离线练习。
/// </summary>
public sealed class ForwardStrikeUserStatisticsService : MonoBehaviour
{
    private const string DefaultApiBaseUrl = "https://api.crazykeyboard.cn";
    private const string PendingFileName = "forward-strike-pending-typing-statistics.json";
    private static ForwardStrikeUserStatisticsService instance;

    public static ForwardStrikeUserStatisticsService Instance
    {
        get
        {
            if (instance == null) EnsureInstance();
            return instance;
        }
    }

    public static ForwardStrikeTypingStatisticsData LatestStatistics { get; private set; }
    public event Action<ForwardStrikeTypingStatisticsData> StatisticsUpdated;

    private const string StatisticsPath = "/api/v1/profile/typing-statistics";
    private const string EventsPath = "/api/v1/profile/typing-statistics/events";
    private string apiBaseUrl = DefaultApiBaseUrl;
    private PendingTypingProgressFile pendingFile;
    private Coroutine pendingUploadCoroutine;

    [Serializable]
    private sealed class TypingStatisticsEventRequest
    {
        public string clientEventId;
        public string articleId;
        public int acceptedCharacters;
        public bool articleCompleted;
    }

    [Serializable]
    private sealed class PendingTypingProgressFile
    {
        public List<PendingTypingProgress> items = new List<PendingTypingProgress>();
    }

    [Serializable]
    private sealed class PendingTypingProgress
    {
        public string userId;
        public string articleId;
        public int acceptedCharacters;
        public bool articleCompleted;
        public string clientEventId;
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        LoadPendingProgress();
    }

    public static ForwardStrikeUserStatisticsService EnsureInstance()
    {
        if (instance != null) return instance;
        GameObject host = new GameObject("ForwardStrikeUserStatisticsService");
        instance = host.AddComponent<ForwardStrikeUserStatisticsService>();
        return instance;
    }

    public void LoadStatistics(Action<bool, ForwardStrikeTypingStatisticsData> completed = null)
    {
        LoadPendingProgress();
        FlushPendingCompletedArticles();
        StartCoroutine(GetStatistics(completed));
    }

    /// <summary>记录本地已通过字数，不会立即请求服务器。</summary>
    public void AccumulateAcceptedCharacters(string articleId, int acceptedCharacters)
    {
        if (acceptedCharacters <= 0 || string.IsNullOrWhiteSpace(articleId)) return;
        LoadPendingProgress();

        string userId = ForwardStrikeAuthSessionStore.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            Debug.LogWarning("[TypingStatistics] 当前没有用户 ID，无法保存本篇文章的统计。", this);
            return;
        }

        PendingTypingProgress progress = FindIncompleteProgress(userId, articleId);
        if (progress == null)
        {
            progress = new PendingTypingProgress
            {
                userId = userId,
                articleId = articleId.Trim(),
                acceptedCharacters = 0
            };
            pendingFile.items.Add(progress);
        }

        progress.acceptedCharacters = acceptedCharacters > int.MaxValue - progress.acceptedCharacters
            ? int.MaxValue
            : progress.acceptedCharacters + acceptedCharacters;
        SavePendingProgress();
    }

    /// <summary>文章完成后，将累计字数与完成事件合并成一次服务器提交。</summary>
    public void CompleteArticleAndUpload(string articleId)
    {
        if (string.IsNullOrWhiteSpace(articleId)) return;
        LoadPendingProgress();

        string userId = ForwardStrikeAuthSessionStore.UserId;
        if (string.IsNullOrWhiteSpace(userId))
        {
            Debug.LogWarning("[TypingStatistics] 当前没有用户 ID，文章完成事件暂留在本地。", this);
            return;
        }

        PendingTypingProgress progress = FindIncompleteProgress(userId, articleId);
        if (progress == null)
        {
            progress = new PendingTypingProgress
            {
                userId = userId,
                articleId = articleId.Trim(),
                acceptedCharacters = 0
            };
            pendingFile.items.Add(progress);
        }

        progress.articleCompleted = true;
        if (string.IsNullOrWhiteSpace(progress.clientEventId))
            progress.clientEventId = Guid.NewGuid().ToString("N");
        SavePendingProgress();
        FlushPendingCompletedArticles();
    }

    public void ConfigureApiBaseUrl(string baseUrl)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl)) apiBaseUrl = baseUrl.TrimEnd('/');
    }

    private IEnumerator GetStatistics(Action<bool, ForwardStrikeTypingStatisticsData> completed)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(BuildUrl(StatisticsPath)))
        {
            ApplyAuthorization(request);
            request.timeout = 20;
            yield return request.SendWebRequest();

            if (!HandleFailure(request, "load_typing_statistics", () => StartCoroutine(GetStatistics(completed))))
            {
                completed?.Invoke(false, null);
                yield break;
            }

            ForwardStrikeTypingStatisticsData data = ParseStatistics(request.downloadHandler.text);
            if (data == null)
            {
                Debug.LogWarning("[TypingStatistics] 服务器统计响应无法解析。", this);
                completed?.Invoke(false, null);
                yield break;
            }
            Publish(data);
            completed?.Invoke(true, data);
        }
    }

    private void FlushPendingCompletedArticles()
    {
        if (pendingUploadCoroutine == null && !string.IsNullOrWhiteSpace(ForwardStrikeAuthSessionStore.UserId))
            pendingUploadCoroutine = StartCoroutine(UploadPendingCompletedArticles());
    }

    private IEnumerator UploadPendingCompletedArticles()
    {
        // 先让 StartCoroutine 返回并保存句柄。
        yield return null;
        while (true)
        {
            PendingTypingProgress progress = FindNextCompletedProgress(ForwardStrikeAuthSessionStore.UserId);
            if (progress == null) break;

            bool succeeded = false;
            yield return PostEvent(progress, success => succeeded = success);
            if (!succeeded) break;
        }
        pendingUploadCoroutine = null;
    }

    private IEnumerator PostEvent(PendingTypingProgress progress, Action<bool> completed)
    {
        TypingStatisticsEventRequest payload = new TypingStatisticsEventRequest
        {
            clientEventId = progress.clientEventId,
            articleId = progress.articleId ?? string.Empty,
            acceptedCharacters = Mathf.Max(0, progress.acceptedCharacters),
            articleCompleted = true
        };
        byte[] body = System.Text.Encoding.UTF8.GetBytes(JsonUtility.ToJson(payload));
        using (UnityWebRequest request = new UnityWebRequest(BuildUrl(EventsPath), UnityWebRequest.kHttpVerbPOST))
        {
            request.uploadHandler = new UploadHandlerRaw(body);
            request.downloadHandler = new DownloadHandlerBuffer();
            request.SetRequestHeader("Content-Type", "application/json");
            ApplyAuthorization(request);
            request.timeout = 20;
            yield return request.SendWebRequest();

            if (!HandleFailure(request, "upload_completed_article_statistics", FlushPendingCompletedArticles))
            {
                completed?.Invoke(false);
                yield break;
            }

            ForwardStrikeTypingStatisticsData data = ParseStatistics(request.downloadHandler.text);
            if (data == null)
            {
                Debug.LogWarning("[TypingStatistics] 文章完成统计响应无法解析；保留本地事件供后续重试。", this);
                completed?.Invoke(false);
                yield break;
            }
            pendingFile.items.Remove(progress);
            SavePendingProgress();
            Publish(data);
            completed?.Invoke(true);
        }
    }

    private PendingTypingProgress FindIncompleteProgress(string userId, string articleId)
    {
        if (pendingFile == null || pendingFile.items == null) return null;
        string normalizedId = articleId.Trim();
        for (int i = pendingFile.items.Count - 1; i >= 0; i--)
        {
            PendingTypingProgress item = pendingFile.items[i];
            if (item != null && !item.articleCompleted &&
                string.Equals(item.userId, userId, StringComparison.Ordinal) &&
                string.Equals(item.articleId, normalizedId, StringComparison.OrdinalIgnoreCase))
                return item;
        }
        return null;
    }

    private PendingTypingProgress FindNextCompletedProgress(string userId)
    {
        if (pendingFile == null || pendingFile.items == null) return null;
        for (int i = 0; i < pendingFile.items.Count; i++)
        {
            PendingTypingProgress item = pendingFile.items[i];
            if (item != null && item.articleCompleted && !string.IsNullOrWhiteSpace(item.clientEventId) &&
                string.Equals(item.userId, userId, StringComparison.Ordinal))
                return item;
        }
        return null;
    }

    private void LoadPendingProgress()
    {
        if (pendingFile != null) return;
        pendingFile = new PendingTypingProgressFile();
        string path = GetPendingProgressPath();
        if (!File.Exists(path)) return;
        try
        {
            PendingTypingProgressFile loaded = JsonUtility.FromJson<PendingTypingProgressFile>(File.ReadAllText(path));
            if (loaded != null && loaded.items != null) pendingFile = loaded;
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[TypingStatistics] 读取本地待上报统计失败：" + exception.Message, this);
        }
    }

    private void SavePendingProgress()
    {
        try
        {
            string path = GetPendingProgressPath();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(pendingFile));
        }
        catch (Exception exception)
        {
            Debug.LogError("[TypingStatistics] 保存本地待上报统计失败：" + exception.Message, this);
        }
    }

    private static string GetPendingProgressPath() =>
        Path.Combine(Application.persistentDataPath, PendingFileName);

    private bool HandleFailure(UnityWebRequest request, string operation, Action retry)
    {
        if (request.result == UnityWebRequest.Result.Success && request.responseCode >= 200 && request.responseCode < 300)
            return true;

        if (request.responseCode == 401)
        {
            ForwardStrikeAuthSessionStore.ClearSession();
            UnityEngine.SceneManagement.SceneManager.LoadScene("Menu");
        }
        else if (request.responseCode == 403)
        {
            ForwardStrikeAuthSessionStore.HandleSubscriptionRejected(operation);
        }
        else if (request.result == UnityWebRequest.Result.ConnectionError || request.responseCode == 0)
        {
            Debug.LogWarning("[TypingStatistics] 网络连接断开。operation=" + operation + "; error=" + request.error, this);
            ForwardStrikeAuthSessionStore.HandleNetworkUnavailable(operation, retry);
        }
        else
        {
            Debug.LogError("[TypingStatistics] 服务器统计请求失败。operation="
                + operation + "; error=" + request.error + "; code=" + request.responseCode, this);
        }
        return false;
    }

    private void Publish(ForwardStrikeTypingStatisticsData data)
    {
        LatestStatistics = data;
        StatisticsUpdated?.Invoke(data);
    }

    private static ForwardStrikeTypingStatisticsData ParseStatistics(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonUtility.FromJson<ForwardStrikeTypingStatisticsData>(json); }
        catch (Exception exception)
        {
            Debug.LogWarning("[TypingStatistics] JSON 解析失败：" + exception.Message);
            return null;
        }
    }

    private static void ApplyAuthorization(UnityWebRequest request)
    {
        string token = ForwardStrikeAuthSessionStore.AccessToken;
        if (!string.IsNullOrWhiteSpace(token)) request.SetRequestHeader("Authorization", "Bearer " + token);
    }

    private string BuildUrl(string path)
    {
        return apiBaseUrl.TrimEnd('/') + "/" + path.TrimStart('/');
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
