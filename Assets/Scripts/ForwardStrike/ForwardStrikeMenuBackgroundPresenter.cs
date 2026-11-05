using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

/// <summary>
/// 主菜单背景服务器更新器。
/// 进入 Menu 和点击开始练习时均后台检查，不等待、不阻塞场景切换。
/// </summary>
public sealed class ForwardStrikeMenuBackgroundPresenter : MonoBehaviour
{
    private const string DefaultApiBaseUrl = "https://api.crazykeyboard.cn";
    private const string MetadataPath = "/api/v1/menu/background";

    [Header("UI")]
    [SerializeField] private Image backgroundImage;
    [Tooltip("服务器没有背景、没有更新或下载失败时使用的默认背景。")]
    [SerializeField] private Sprite defaultBackground;

    [Header("服务器")]
    [SerializeField] private string apiBaseUrl = DefaultApiBaseUrl;
    [SerializeField] private bool logRequests = true;

    [Serializable]
    private sealed class MenuBackgroundResponse
    {
        public string backgroundId;
        public string version;
        public string imageUrl;
    }

    private string loadedVersion = string.Empty;
    private Sprite loadedRemoteSprite;
    private Coroutine checkRoutine;

    private void Awake()
    {
        if (backgroundImage != null && backgroundImage.sprite == null && defaultBackground != null)
            backgroundImage.sprite = defaultBackground;
    }

    public void ConfigureApiBaseUrl(string baseUrl)
    {
        if (!string.IsNullOrWhiteSpace(baseUrl)) apiBaseUrl = baseUrl.TrimEnd('/');
    }

    /// <summary>
    /// 后台检查服务器背景，不等待结果，不阻塞进入 PlayScene。
    /// </summary>
    public void CheckInBackground()
    {
        if (!isActiveAndEnabled) return;
        if (checkRoutine != null) StopCoroutine(checkRoutine);
        checkRoutine = StartCoroutine(CheckBackgroundCoroutine());
    }

    public void ApplyDefaultBackground()
    {
        if (backgroundImage != null && defaultBackground != null)
            backgroundImage.sprite = defaultBackground;
        loadedVersion = string.Empty;
        loadedRemoteSprite = null;
    }

    private IEnumerator CheckBackgroundCoroutine()
    {
        checkRoutine = null;
        using (UnityWebRequest metadataRequest = UnityWebRequest.Get(BuildUrl(MetadataPath)))
        {
            ApplyAuthorization(metadataRequest);
            metadataRequest.timeout = 10;
            yield return metadataRequest.SendWebRequest();

            if (metadataRequest.result != UnityWebRequest.Result.Success || metadataRequest.responseCode < 200 || metadataRequest.responseCode >= 300)
            {
                Log("服务器没有可用背景，继续使用默认背景。code=" + metadataRequest.responseCode);
                yield break;
            }

            MenuBackgroundResponse metadata = Parse(metadataRequest.downloadHandler.text);
            if (metadata == null || string.IsNullOrWhiteSpace(metadata.imageUrl) || string.IsNullOrWhiteSpace(metadata.version))
            {
                Log("背景元数据为空或不完整，继续使用默认背景。");
                yield break;
            }

            if (string.Equals(metadata.version, loadedVersion, StringComparison.Ordinal) && loadedRemoteSprite != null)
            {
                Log("服务器背景版本未变化：" + metadata.version);
                yield break;
            }

            using (UnityWebRequest imageRequest = UnityWebRequestTexture.GetTexture(BuildUrl(metadata.imageUrl)))
            {
                ApplyAuthorization(imageRequest);
                imageRequest.timeout = 20;
                yield return imageRequest.SendWebRequest();
                if (imageRequest.result != UnityWebRequest.Result.Success)
                {
                    Log("服务器背景下载失败，继续使用当前背景。error=" + imageRequest.error);
                    yield break;
                }

                Texture2D texture = DownloadHandlerTexture.GetContent(imageRequest);
                if (texture == null)
                {
                    Log("服务器背景图片为空，继续使用当前背景。");
                    yield break;
                }

                Sprite sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                sprite.name = "RemoteMenuBackground_" + metadata.version;
                loadedRemoteSprite = sprite;
                loadedVersion = metadata.version;
                if (backgroundImage != null) backgroundImage.sprite = sprite;
                Log("服务器背景已更新，version=" + metadata.version);
            }
        }
    }

    private static MenuBackgroundResponse Parse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonUtility.FromJson<MenuBackgroundResponse>(json); }
        catch (Exception) { return null; }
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

    private void Log(string message)
    {
        if (logRequests) Debug.Log("[MenuBackground] " + message, this);
    }
}
