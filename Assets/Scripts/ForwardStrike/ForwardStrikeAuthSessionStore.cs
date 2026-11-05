using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 认证会话的最小本地缓存。
/// 正式接入服务器时，accessToken、refreshToken 和订阅状态应由服务器响应更新。
/// </summary>
public static class ForwardStrikeAuthSessionStore
{
    private const string AccessTokenKey = "forward-strike.auth.access-token";
    private const string RefreshTokenKey = "forward-strike.auth.refresh-token";
    private const string UserIdKey = "forward-strike.auth.user-id";
    private const string UserNameKey = "forward-strike.auth.user-name";
    private const string SubscriptionActiveKey = "forward-strike.auth.subscription-active";
    private static bool subscriptionRedirecting;

    public static bool HasCredentials => !string.IsNullOrWhiteSpace(PlayerPrefs.GetString(AccessTokenKey, string.Empty));
    public static string AccessToken => PlayerPrefs.GetString(AccessTokenKey, string.Empty);
    public static string RefreshToken => PlayerPrefs.GetString(RefreshTokenKey, string.Empty);
    public static string UserId => PlayerPrefs.GetString(UserIdKey, string.Empty);
    public static string UserName => PlayerPrefs.GetString(UserNameKey, string.Empty);
    public static bool SubscriptionActive => PlayerPrefs.GetInt(SubscriptionActiveKey, 0) == 1;

    public static void SaveSession(string userId, string userName, string accessToken, string refreshToken, bool subscriptionActive)
    {
        PlayerPrefs.SetString(UserIdKey, userId ?? string.Empty);
        PlayerPrefs.SetString(UserNameKey, userName ?? string.Empty);
        PlayerPrefs.SetString(AccessTokenKey, accessToken ?? string.Empty);
        PlayerPrefs.SetString(RefreshTokenKey, refreshToken ?? string.Empty);
        PlayerPrefs.SetInt(SubscriptionActiveKey, subscriptionActive ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void SetSubscriptionActive(bool active)
    {
        PlayerPrefs.SetInt(SubscriptionActiveKey, active ? 1 : 0);
        PlayerPrefs.Save();
    }

    public static void HandleSubscriptionRejected(string operation)
    {
        SetSubscriptionActive(false);
        Debug.LogWarning("[AuthSession] 服务器拒绝请求，订阅无效。operation=" + operation);
        if (subscriptionRedirecting) return;
        subscriptionRedirecting = true;
        SceneManager.LoadScene("Menu");
    }

    public static void HandleNetworkUnavailable(string operation)
    {
        Debug.LogWarning("[AuthSession] 网络不可用，不能继续练习。operation=" + operation);
        ClearSession();
        if (subscriptionRedirecting) return;
        subscriptionRedirecting = true;
        SceneManager.LoadScene("Menu");
    }

    public static void ResetSubscriptionRedirectState()
    {
        subscriptionRedirecting = false;
    }

    public static void ClearSession()
    {
        PlayerPrefs.DeleteKey(AccessTokenKey);
        PlayerPrefs.DeleteKey(RefreshTokenKey);
        PlayerPrefs.DeleteKey(UserIdKey);
        PlayerPrefs.DeleteKey(UserNameKey);
        PlayerPrefs.DeleteKey(SubscriptionActiveKey);
        PlayerPrefs.Save();
    }
}
