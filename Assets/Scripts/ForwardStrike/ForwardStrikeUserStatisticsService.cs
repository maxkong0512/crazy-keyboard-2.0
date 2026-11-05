using System;
using System.Collections;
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

    [Serializable]
    private sealed class TypingStatisticsEventRequest
    {
        public string clientEventId;
        public string articleId;
        public int acceptedCharacters;
        public bool articleCompleted;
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
        StartCoroutine(GetStatistics(completed));
    }

    public void UploadEvent(string articleId, int acceptedCharacters, bool articleCompleted,
        Action<bool, ForwardStrikeTypingStatisticsData> completed = null)
    {
        if (acceptedCharacters < 0) acceptedCharacters = 0;
        StartCoroutine(PostEvent(articleId, acceptedCharacters, articleCompleted, completed));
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

            if (!HandleFailure(request, "load_typing_statistics"))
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

    private IEnumerator PostEvent(string articleId, int acceptedCharacters, bool articleCompleted,
        Action<bool, ForwardStrikeTypingStatisticsData> completed)
    {
        TypingStatisticsEventRequest payload = new TypingStatisticsEventRequest
        {
            clientEventId = Guid.NewGuid().ToString("N"),
            articleId = articleId ?? string.Empty,
            acceptedCharacters = acceptedCharacters,
            articleCompleted = articleCompleted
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

            if (!HandleFailure(request, "upload_typing_statistics"))
            {
                completed?.Invoke(false, null);
                yield break;
            }

            ForwardStrikeTypingStatisticsData data = ParseStatistics(request.downloadHandler.text);
            if (data == null)
            {
                Debug.LogWarning("[TypingStatistics] 服务器统计提交响应无法解析。", this);
                completed?.Invoke(false, null);
                yield break;
            }
            Publish(data);
            completed?.Invoke(true, data);
        }
    }

    private bool HandleFailure(UnityWebRequest request, string operation)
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
        else
        {
            Debug.LogError("[TypingStatistics] 服务器统计请求失败，拒绝继续练习。operation="
                + operation + "; error=" + request.error + "; code=" + request.responseCode, this);
            ForwardStrikeAuthSessionStore.HandleNetworkUnavailable(operation);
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
