using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;

/// <summary>
/// Requests the server's recommended Fighter id before entering PlayScene.
/// Resource download remains the responsibility of the PlayScene Addressables service.
/// </summary>
public sealed class ForwardStrikeRecommendedFighterService : MonoBehaviour
{
    [SerializeField] private string apiBaseUrl = "https://api.crazykeyboard.cn";
    [SerializeField] private string recommendationEndpoint = "/api/v1/fighters/recommendation";
    [SerializeField, Min(5)] private int requestTimeoutSeconds = 15;

    [Serializable]
    private sealed class RecommendationResponse
    {
        public string fighterId;
    }

    [Serializable]
    private sealed class ApiError
    {
        public string error;
    }

    public void ConfigureRemoteServer(string baseUrl)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl))
            apiBaseUrl = baseUrl.Trim().TrimEnd('/');
    }

    public IEnumerator RequestRecommendation(Action<string, string> completed)
    {
        string url = BuildUrl();
        if (string.IsNullOrWhiteSpace(url))
        {
            completed?.Invoke(string.Empty, "推荐 Fighter 接口地址无效。");
            yield break;
        }

        string token = ForwardStrikeAuthSessionStore.AccessToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            completed?.Invoke(string.Empty, "登录凭证不存在，无法请求推荐 Fighter。");
            yield break;
        }

        string fighterId = string.Empty;
        string error = string.Empty;
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = Mathf.Max(5, requestTimeoutSeconds);
            request.SetRequestHeader("Authorization", "Bearer " + token);
            request.SetRequestHeader("Accept", "application/json");
            yield return request.SendWebRequest();

            string body = request.downloadHandler == null ? string.Empty : request.downloadHandler.text;
            if (request.responseCode == 403 && ContainsSubscriptionRequired(body))
            {
                ForwardStrikeAuthSessionStore.HandleSubscriptionRejected("RecommendedFighter");
                error = "服务器拒绝访问：订阅无效或已过期。";
            }
            else if (request.result != UnityWebRequest.Result.Success)
            {
                error = "推荐 Fighter 请求失败（HTTP " + request.responseCode + "）:" + request.error;
            }
            else
            {
                try
                {
                    RecommendationResponse response = JsonUtility.FromJson<RecommendationResponse>(body);
                    fighterId = response == null || string.IsNullOrWhiteSpace(response.fighterId)
                        ? string.Empty
                        : response.fighterId.Trim();
                    if (string.IsNullOrWhiteSpace(fighterId))
                        error = "服务器未返回推荐 Fighter。";
                }
                catch (Exception exception)
                {
                    error = "解析推荐 Fighter 响应失败：" + exception.Message;
                }
            }
        }

        completed?.Invoke(fighterId, error);
    }

    private string BuildUrl()
    {
        string baseUrl = string.IsNullOrWhiteSpace(apiBaseUrl) ? string.Empty : apiBaseUrl.Trim().TrimEnd('/');
        string path = string.IsNullOrWhiteSpace(recommendationEndpoint)
            ? "/api/v1/fighters/recommendation"
            : recommendationEndpoint.Trim();
        if (!path.StartsWith("/", StringComparison.Ordinal)) path = "/" + path;
        if (!Uri.TryCreate(baseUrl + path, UriKind.Absolute, out Uri uri)) return string.Empty;
        if (!string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)) return string.Empty;
        return uri.AbsoluteUri;
    }

    private static bool ContainsSubscriptionRequired(string body)
    {
        if (string.IsNullOrEmpty(body)) return false;
        if (body.IndexOf("subscription_required", StringComparison.OrdinalIgnoreCase) >= 0) return true;
        try
        {
            ApiError error = JsonUtility.FromJson<ApiError>(body);
            return error != null && string.Equals(error.error, "subscription_required", StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;
        }
    }
}
