using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.AddressableAssets.ResourceLocators;
using UnityEngine.Networking;
using UnityEngine.ResourceManagement.AsyncOperations;
using UnityEngine.ResourceManagement.ResourceLocations;

/// <summary>
/// Loads user-entitled Fighters from a server-authorized catalog and Unity Addressables.
/// The backend, not local PlayerPrefs, is the authority for subscription access.
/// </summary>
[DefaultExecutionOrder(-100)]
public sealed class ForwardStrikeAddressablesFighterService : MonoBehaviour
{
    [Header("服务端目录")]
    [SerializeField] private string apiBaseUrl = "https://api.crazykeyboard.cn";
    [SerializeField] private string catalogEndpoint = "/api/v1/fighters/catalog";
    [SerializeField, Min(5)] private int requestTimeoutSeconds = 30;
    [SerializeField] private bool allowInsecureLoopbackForDevelopment;
    [SerializeField] private bool refreshCatalogOnStart = true;
    [SerializeField, Min(0f)] private float catalogRefreshIntervalSeconds;

    [Header("Addressables 网络安全")]
    [Tooltip("允许携带登录 Bearer token 的 Addressables 主机名。仅填写 HTTPS、受控的 API/CDN 主机；不要填写通配符。")]
    [SerializeField] private string[] trustedAddressablesHosts = new string[0];

    [Header("加载行为")]
    [SerializeField] private bool logProgress;

    private const string CatalogRevisionPreferenceKey = "forward-strike.remote-fighters.catalog-revision";
    private const string FighterVersionPreferencePrefix = "forward-strike.remote-fighters.version.";
    private readonly Dictionary<int, AsyncOperationHandle<GameObject>> ownedInstances =
        new Dictionary<int, AsyncOperationHandle<GameObject>>();
    private Coroutine activeRoutine;
    private ForwardStrikeFighterCatalogResponseEnvelope lastEnvelope;
    private bool addressablesInitialized;
    private bool operationBusy;

    // Separate envelope so JsonUtility can deserialize API errors without leaking server details to logs.
    [Serializable]
    private sealed class ForwardStrikeFighterCatalogResponseEnvelope
    {
        public int schemaVersion;
        public long catalogRevision;
        public string expiresAtUtc;
        public ForwardStrikeRemoteFighterMetadata[] fighters;
    }

    [Serializable]
    private sealed class ForwardStrikeRemoteApiError
    {
        public string code;
        public string message;
    }

    public event Action<ForwardStrikeRemoteFighterProgress> ProgressChanged;
    public event Action<ForwardStrikeRemoteFighterCatalog> CatalogRefreshed;

    public IReadOnlyList<ForwardStrikeRemoteFighterMetadata> AvailableFighters =>
        lastEnvelope == null || lastEnvelope.fighters == null
            ? (IReadOnlyList<ForwardStrikeRemoteFighterMetadata>)Array.Empty<ForwardStrikeRemoteFighterMetadata>()
            : lastEnvelope.fighters;
    public bool IsBusy => operationBusy;

    private void OnEnable()
    {
        InstallAddressablesAuthorizationHook();
    }

    private IEnumerator Start()
    {
        if (refreshCatalogOnStart)
        {
            yield return null;
            RefreshCatalog();
        }

        while (catalogRefreshIntervalSeconds > 0f)
        {
            yield return new WaitForSecondsRealtime(catalogRefreshIntervalSeconds);
            if (!operationBusy)
                RefreshCatalog();
        }
    }

    private void OnDestroy()
    {
        if (activeRoutine != null)
        {
            StopCoroutine(activeRoutine);
            activeRoutine = null;
        }

        foreach (KeyValuePair<int, AsyncOperationHandle<GameObject>> pair in ownedInstances)
        {
            if (pair.Value.IsValid())
                Addressables.ReleaseInstance(pair.Value);
        }
        ownedInstances.Clear();

        if (authorizationHookOwner == this)
        {
            Addressables.WebRequestOverride = null;
            authorizationHookOwner = null;
        }
    }

    private static ForwardStrikeAddressablesFighterService authorizationHookOwner;

    /// <summary>Refreshes the server-authorized list and updates any changed remote Addressables catalog.</summary>
    public bool RefreshCatalog(Action<bool, string> completed = null)
    {
        if (operationBusy)
            return false;

        operationBusy = true;
        activeRoutine = StartCoroutine(RefreshCatalogRoutine(completed));
        return true;
    }

    /// <summary>Loads and switches to a server-authorized Fighter id.</summary>
    public bool LoadAndSwitchById(
        string fighterId,
        ForwardStrikeFighterGroupController group,
        Transform sharedSpawnPoint = null)
    {
        if (operationBusy || group == null || string.IsNullOrWhiteSpace(fighterId))
            return false;
        if (!group.TryBeginRemoteSwitch())
            return false;

        operationBusy = true;
        activeRoutine = StartCoroutine(SwitchByIdRoutine(fighterId.Trim(), group, sharedSpawnPoint));
        return true;
    }

    /// <summary>Cycles to the next entitled Fighter in server sort order.</summary>
    public bool LoadNextFighter(
        ForwardStrikeFighterGroupController group,
        Transform sharedSpawnPoint = null)
    {
        if (operationBusy || group == null)
            return false;
        if (!group.TryBeginRemoteSwitch())
            return false;

        operationBusy = true;
        activeRoutine = StartCoroutine(LoadNextRoutine(group, sharedSpawnPoint));
        return true;
    }

    /// <summary>
    /// Releases a Fighter instance created by this service. Non-Addressables scene objects are ignored.
    /// </summary>
    public bool ReleaseInstance(GameObject instance)
    {
        if (instance == null)
            return false;

        int instanceId = instance.GetInstanceID();
        if (!ownedInstances.TryGetValue(instanceId, out AsyncOperationHandle<GameObject> handle))
            return false;

        ownedInstances.Remove(instanceId);
        return handle.IsValid() && Addressables.ReleaseInstance(handle);
    }

    private IEnumerator RefreshCatalogRoutine(Action<bool, string> completed)
    {
        ForwardStrikeFighterCatalogResponseEnvelope envelope = null;
        string error = string.Empty;
        yield return FetchAndUpdateCatalog((value, message) =>
        {
            envelope = value;
            error = message;
        });

        operationBusy = false;
        activeRoutine = null;
        completed?.Invoke(envelope != null, error);
    }

    private IEnumerator SwitchByIdRoutine(
        string fighterId,
        ForwardStrikeFighterGroupController group,
        Transform sharedSpawnPoint)
    {
        yield return SwitchRoutine(fighterId, group, sharedSpawnPoint);
        operationBusy = false;
        activeRoutine = null;
    }

    private IEnumerator LoadNextRoutine(
        ForwardStrikeFighterGroupController group,
        Transform sharedSpawnPoint)
    {
        ForwardStrikeFighterCatalogResponseEnvelope envelope = null;
        string error = string.Empty;
        yield return FetchAndUpdateCatalog((value, message) =>
        {
            envelope = value;
            error = message;
        });

        if (envelope == null)
        {
            FailSwitch(group, string.Empty, error);
            operationBusy = false;
            activeRoutine = null;
            yield break;
        }

        List<ForwardStrikeRemoteFighterMetadata> allowed = GetEntitledFighters(envelope);
        if (allowed.Count == 0)
        {
            FailSwitch(group, string.Empty, "服务端没有返回当前账号可使用的 Fighter。");
            operationBusy = false;
            activeRoutine = null;
            yield break;
        }

        allowed.Sort((a, b) =>
        {
            int order = a.sortOrder.CompareTo(b.sortOrder);
            return order != 0 ? order : string.Compare(a.fighterId, b.fighterId, StringComparison.OrdinalIgnoreCase);
        });

        string currentId = group.CurrentFighterId;
        int currentIndex = -1;
        for (int i = 0; i < allowed.Count; i++)
        {
            if (string.Equals(allowed[i].fighterId, currentId, StringComparison.OrdinalIgnoreCase))
            {
                currentIndex = i;
                break;
            }
        }

        ForwardStrikeRemoteFighterMetadata selected = allowed[(currentIndex + 1) % allowed.Count];
        if (allowed.Count == 1 && string.Equals(selected.fighterId, currentId, StringComparison.OrdinalIgnoreCase))
        {
            FailSwitch(group, selected.fighterId, "目录中只有当前 Fighter，没有可切换的其他角色。");
            operationBusy = false;
            activeRoutine = null;
            yield break;
        }

        yield return LoadSelectedFighter(selected, envelope, group, sharedSpawnPoint);
        operationBusy = false;
        activeRoutine = null;
    }

    private IEnumerator SwitchRoutine(
        string fighterId,
        ForwardStrikeFighterGroupController group,
        Transform sharedSpawnPoint)
    {
        ForwardStrikeFighterCatalogResponseEnvelope envelope = null;
        string error = string.Empty;
        yield return FetchAndUpdateCatalog((value, message) =>
        {
            envelope = value;
            error = message;
        });

        if (envelope == null)
        {
            FailSwitch(group, fighterId, error);
            yield break;
        }

        ForwardStrikeRemoteFighterMetadata metadata = FindFighter(envelope.fighters, fighterId);
        if (metadata == null)
        {
            FailSwitch(group, fighterId, "服务器目录中不存在此 Fighter，或该角色未向当前账号开放。");
            yield break;
        }

        yield return LoadSelectedFighter(metadata, envelope, group, sharedSpawnPoint);
    }

    private IEnumerator LoadSelectedFighter(
        ForwardStrikeRemoteFighterMetadata metadata,
        ForwardStrikeFighterCatalogResponseEnvelope envelope,
        ForwardStrikeFighterGroupController group,
        Transform sharedSpawnPoint)
    {
        if (metadata == null || group == null)
        {
            FailSwitch(group, metadata == null ? string.Empty : metadata.fighterId, "Fighter 加载参数无效。");
            yield break;
        }

        if (!metadata.isEntitled)
        {
            FailSwitch(group, metadata.fighterId,
                metadata.requiresSubscription ? "该 Fighter 需要有效订阅，服务器未授予访问权限。" : "服务器未授予此 Fighter 的访问权限。");
            yield break;
        }

        if (string.IsNullOrWhiteSpace(metadata.fighterId) ||
            string.IsNullOrWhiteSpace(metadata.addressKey) || metadata.contentVersion < 1)
        {
            FailSwitch(group, metadata.fighterId, "Fighter 目录字段不完整（fighterId、addressKey、contentVersion）。");
            yield break;
        }

        string expectedAddressVersionSuffix = "/v" + metadata.contentVersion.ToString(CultureInfo.InvariantCulture);
        if (!metadata.addressKey.TrimEnd('/').EndsWith(expectedAddressVersionSuffix, StringComparison.OrdinalIgnoreCase))
        {
            FailSwitch(group, metadata.fighterId,
                "Addressables 地址必须以 /v" + metadata.contentVersion + " 结尾，确保地址版本与服务端 contentVersion 一致。");
            yield break;
        }

        if (!IsClientVersionSupported(metadata.minimumClientVersion, out string versionError))
        {
            FailSwitch(group, metadata.fighterId, versionError);
            yield break;
        }

        string cachedVersionKey = FighterVersionPreferencePrefix + metadata.fighterId;
        int cachedContentVersion = PlayerPrefs.GetInt(cachedVersionKey, 0);
        if (cachedContentVersion > metadata.contentVersion)
        {
            FailSwitch(group, metadata.fighterId,
                "检测到 Fighter 内容版本回退（本地 " + cachedContentVersion + "，服务端 " + metadata.contentVersion + "）；拒绝加载旧内容。");
            yield break;
        }

        Report(metadata.fighterId, ForwardStrikeRemoteFighterLoadStage.CheckingCache, 0f, 0, 0,
            cachedContentVersion == metadata.contentVersion ? "检查 Addressables 本地缓存…" : "发现 Fighter 新版本，检查远程依赖…");

        AsyncOperationHandle<long> sizeHandle = Addressables.GetDownloadSizeAsync(metadata.addressKey);
        yield return sizeHandle;
        if (sizeHandle.Status != AsyncOperationStatus.Succeeded)
        {
            string message = sizeHandle.OperationException == null ? "无法计算 Fighter 下载大小。" : sizeHandle.OperationException.Message;
            Addressables.Release(sizeHandle);
            FailSwitch(group, metadata.fighterId, "Addressables 版本/资源键校验失败：" + message);
            yield break;
        }

        long bytesToDownload = sizeHandle.Result;
        Addressables.Release(sizeHandle);

        if (bytesToDownload > 0)
        {
            AsyncOperationHandle downloadHandle = Addressables.DownloadDependenciesAsync(metadata.addressKey, false);
            while (!downloadHandle.IsDone)
            {
                DownloadStatus status = downloadHandle.GetDownloadStatus();
                long total = status.TotalBytes > 0 ? status.TotalBytes : bytesToDownload;
                Report(metadata.fighterId, ForwardStrikeRemoteFighterLoadStage.DownloadingDependencies,
                    status.Percent, status.DownloadedBytes, total,
                    FormatBytes(status.DownloadedBytes) + " / " + FormatBytes(total));
                yield return null;
            }

            if (downloadHandle.Status != AsyncOperationStatus.Succeeded)
            {
                string message = downloadHandle.OperationException == null ? "下载 Fighter 资源失败。" : downloadHandle.OperationException.Message;
                Addressables.Release(downloadHandle);
                FailSwitch(group, metadata.fighterId, message);
                yield break;
            }

            Report(metadata.fighterId, ForwardStrikeRemoteFighterLoadStage.DownloadingDependencies,
                1f, bytesToDownload, bytesToDownload, "下载完成；资源已进入 Addressables 缓存。");
            Addressables.Release(downloadHandle);
        }
        else
        {
            Report(metadata.fighterId, ForwardStrikeRemoteFighterLoadStage.CheckingCache,
                1f, 0, 0, "依赖已缓存，无需下载。");
        }

        AsyncOperationHandle<IList<IResourceLocation>> locationsHandle =
            Addressables.LoadResourceLocationsAsync(metadata.addressKey, typeof(GameObject));
        yield return locationsHandle;
        bool hasLocation = locationsHandle.Status == AsyncOperationStatus.Succeeded &&
            locationsHandle.Result != null && locationsHandle.Result.Count > 0;
        if (locationsHandle.IsValid())
            Addressables.Release(locationsHandle);
        if (!hasLocation)
        {
            FailSwitch(group, metadata.fighterId, "Addressables 远程目录中找不到该 Fighter 的 GameObject 地址；请核对 addressKey 与已发布目录。");
            yield break;
        }

        Report(metadata.fighterId, ForwardStrikeRemoteFighterLoadStage.Instantiating, 0f, 0, 0, "资源校验通过，正在创建角色…");
        AsyncOperationHandle<GameObject> instanceHandle =
            Addressables.InstantiateAsync(metadata.addressKey, group.transform, false);
        yield return instanceHandle;
        if (instanceHandle.Status != AsyncOperationStatus.Succeeded || instanceHandle.Result == null)
        {
            string message = instanceHandle.OperationException == null ? "Addressables 实例化 Fighter 失败。" : instanceHandle.OperationException.Message;
            if (instanceHandle.IsValid())
                Addressables.Release(instanceHandle);
            FailSwitch(group, metadata.fighterId, message);
            yield break;
        }

        GameObject instance = instanceHandle.Result;
        instance.name = metadata.fighterId;
        instance.SetActive(false);
        ForwardStrikeFighterController nextFighter = instance.GetComponent<ForwardStrikeFighterController>();
        if (nextFighter == null)
            nextFighter = instance.AddComponent<ForwardStrikeFighterController>();

        ForwardStrikeFighterController previousFighter = group.CommitRemoteFighter(nextFighter, sharedSpawnPoint);
        if (previousFighter == null && group.CurrentFighter != nextFighter)
        {
            Addressables.ReleaseInstance(instanceHandle);
            FailSwitch(group, metadata.fighterId, "当前 Fighter 状态已变化，无法安全提交角色切换。");
            yield break;
        }

        ownedInstances[instance.GetInstanceID()] = instanceHandle;
        if (previousFighter != null && previousFighter != nextFighter)
            ReleaseInstance(previousFighter.gameObject);

        PlayerPrefs.SetInt(cachedVersionKey, metadata.contentVersion);
        PlayerPrefs.SetString(CatalogRevisionPreferenceKey, envelope.catalogRevision.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
        group.RememberCurrentFighter();
        Report(metadata.fighterId, ForwardStrikeRemoteFighterLoadStage.Completed, 1f, bytesToDownload, bytesToDownload,
            "Fighter 已加载并切换：" + metadata.displayName);
    }

    private IEnumerator FetchAndUpdateCatalog(Action<ForwardStrikeFighterCatalogResponseEnvelope, string> completed)
    {
        Report(string.Empty, ForwardStrikeRemoteFighterLoadStage.RequestingCatalog, 0f, 0, 0, "正在向服务器校验登录状态与 Fighter 权限…");
        ForwardStrikeFighterCatalogResponseEnvelope envelope = null;
        string error = string.Empty;
        yield return RequestAuthorizedCatalog((value, message) =>
        {
            envelope = value;
            error = message;
        });

        if (envelope == null)
        {
            completed?.Invoke(null, error);
            yield break;
        }

        if (envelope.schemaVersion != 1 || envelope.catalogRevision < 1 || envelope.fighters == null)
        {
            completed?.Invoke(null, "服务器 Fighter 目录版本或字段无效。");
            yield break;
        }

        if (!DateTime.TryParse(envelope.expiresAtUtc, CultureInfo.InvariantCulture,
                DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out DateTime expiresAt) ||
            expiresAt <= DateTime.UtcNow)
        {
            completed?.Invoke(null, "服务器 Fighter 目录已过期或缺少有效 expiresAtUtc。");
            yield break;
        }

        long savedRevision = 0;
        long.TryParse(PlayerPrefs.GetString(CatalogRevisionPreferenceKey, "0"), NumberStyles.Integer,
            CultureInfo.InvariantCulture, out savedRevision);
        if (envelope.catalogRevision < savedRevision)
        {
            completed?.Invoke(null, "检测到服务端 Fighter 目录修订号回退；拒绝使用过期目录。");
            yield break;
        }

        HashSet<string> ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < envelope.fighters.Length; i++)
        {
            ForwardStrikeRemoteFighterMetadata fighter = envelope.fighters[i];
            if (fighter == null || string.IsNullOrWhiteSpace(fighter.fighterId))
                continue;
            if (!ids.Add(fighter.fighterId.Trim()))
            {
                completed?.Invoke(null, "服务器 Fighter 目录存在重复 fighterId：" + fighter.fighterId);
                yield break;
            }
        }

        yield return UpdateAddressablesCatalog(errorMessage => error = errorMessage);
        if (!string.IsNullOrEmpty(error))
        {
            completed?.Invoke(null, error);
            yield break;
        }

        lastEnvelope = envelope;
        PlayerPrefs.SetString(CatalogRevisionPreferenceKey,
            envelope.catalogRevision.ToString(CultureInfo.InvariantCulture));
        PlayerPrefs.Save();
        CatalogRefreshed?.Invoke(ToPublicCatalog(envelope));
        completed?.Invoke(envelope, string.Empty);
    }

    private IEnumerator RequestAuthorizedCatalog(Action<ForwardStrikeFighterCatalogResponseEnvelope, string> completed)
    {
        if (!TryBuildCatalogUrl(out string url, out string urlError))
        {
            completed?.Invoke(null, urlError);
            yield break;
        }

        string token = ForwardStrikeAuthSessionStore.AccessToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            completed?.Invoke(null, "登录凭证不存在；需要重新登录后才能加载远程 Fighter。");
            yield break;
        }

        ForwardStrikeFighterCatalogResponseEnvelope response = null;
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
                ForwardStrikeAuthSessionStore.HandleSubscriptionRejected("RemoteFighterCatalog");
                error = "服务器拒绝访问：订阅无效或已过期。";
            }
            else if (request.result != UnityWebRequest.Result.Success)
            {
                error = "Fighter 目录请求失败（HTTP " + request.responseCode + "）：" + request.error;
            }
            else
            {
                try
                {
                    response = JsonUtility.FromJson<ForwardStrikeFighterCatalogResponseEnvelope>(body);
                    if (response == null)
                        error = "服务器 Fighter 目录响应为空。";
                }
                catch (Exception exception)
                {
                    error = "解析服务器 Fighter 目录失败：" + exception.Message;
                }
            }
        }

        completed?.Invoke(response, error);
    }

    private IEnumerator UpdateAddressablesCatalog(Action<string> completed)
    {
        if (!addressablesInitialized)
        {
            AsyncOperationHandle<IResourceLocator> initHandle = Addressables.InitializeAsync();
            yield return initHandle;
            if (initHandle.Status != AsyncOperationStatus.Succeeded)
            {
                string initError = initHandle.OperationException == null ? "Addressables 初始化失败。" : initHandle.OperationException.Message;
                if (initHandle.IsValid()) Addressables.Release(initHandle);
                completed?.Invoke(initError);
                yield break;
            }
            addressablesInitialized = true;
            if (initHandle.IsValid()) Addressables.Release(initHandle);
        }

        Report(string.Empty, ForwardStrikeRemoteFighterLoadStage.UpdatingAddressablesCatalog, 0f, 0, 0,
            "正在检查远程 Addressables 目录更新…");
        AsyncOperationHandle<List<string>> checkHandle = Addressables.CheckForCatalogUpdates(false);
        yield return checkHandle;
        if (checkHandle.Status != AsyncOperationStatus.Succeeded)
        {
            string checkError = checkHandle.OperationException == null ? "检查 Addressables 目录更新失败。" : checkHandle.OperationException.Message;
            if (checkHandle.IsValid()) Addressables.Release(checkHandle);
            completed?.Invoke(checkError);
            yield break;
        }

        List<string> catalogs = checkHandle.Result;
        if (checkHandle.IsValid()) Addressables.Release(checkHandle);
        if (catalogs == null || catalogs.Count == 0)
        {
            Report(string.Empty, ForwardStrikeRemoteFighterLoadStage.UpdatingAddressablesCatalog, 1f, 0, 0,
                "Addressables 目录已是最新版本。");
            completed?.Invoke(string.Empty);
            yield break;
        }

        AsyncOperationHandle<List<IResourceLocator>> updateHandle = Addressables.UpdateCatalogs(catalogs, false);
        while (!updateHandle.IsDone)
        {
            Report(string.Empty, ForwardStrikeRemoteFighterLoadStage.UpdatingAddressablesCatalog,
                updateHandle.PercentComplete, 0, 0, "正在更新 Addressables 目录…");
            yield return null;
        }

        if (updateHandle.Status != AsyncOperationStatus.Succeeded)
        {
            string updateError = updateHandle.OperationException == null ? "更新 Addressables 目录失败。" : updateHandle.OperationException.Message;
            if (updateHandle.IsValid()) Addressables.Release(updateHandle);
            completed?.Invoke(updateError);
            yield break;
        }

        if (updateHandle.IsValid()) Addressables.Release(updateHandle);
        Report(string.Empty, ForwardStrikeRemoteFighterLoadStage.UpdatingAddressablesCatalog, 1f, 0, 0,
            "Addressables 目录更新完成。");
        completed?.Invoke(string.Empty);
    }

    private void InstallAddressablesAuthorizationHook()
    {
        authorizationHookOwner = this;
        Addressables.WebRequestOverride = ApplyAuthorizedAddressablesHeaders;
    }

    private static void ApplyAuthorizedAddressablesHeaders(UnityWebRequest request)
    {
        ForwardStrikeAddressablesFighterService owner = authorizationHookOwner;
        if (owner == null || request == null)
            return;

        if (!Uri.TryCreate(request.url, UriKind.Absolute, out Uri uri) ||
            (!string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) &&
             !string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase)))
            return;

        if (!owner.IsTrustedAddressablesUrl(request.url))
        {
            request.Abort();
            return;
        }

        // Do not forward an authenticated Addressables request through a cross-host redirect.
        request.redirectLimit = 0;

        string token = ForwardStrikeAuthSessionStore.AccessToken;
        if (!string.IsNullOrWhiteSpace(token))
            request.SetRequestHeader("Authorization", "Bearer " + token);
    }

    private bool IsTrustedAddressablesUrl(string rawUrl)
    {
        if (!Uri.TryCreate(rawUrl, UriKind.Absolute, out Uri uri))
            return false;
        if (!IsSecureOrAllowedLoopback(uri))
            return false;

        if (trustedAddressablesHosts != null)
        {
            for (int i = 0; i < trustedAddressablesHosts.Length; i++)
            {
                string host = trustedAddressablesHosts[i] == null ? string.Empty : trustedAddressablesHosts[i].Trim();
                if (host.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
                    host.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                {
                    if (Uri.TryCreate(host, UriKind.Absolute, out Uri hostUri))
                        host = hostUri.Host;
                }
                if (string.Equals(uri.Host, host, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }

        if (Uri.TryCreate(apiBaseUrl, UriKind.Absolute, out Uri apiUri) &&
            string.Equals(uri.Host, apiUri.Host, StringComparison.OrdinalIgnoreCase))
            return true;
        return false;
    }

    private bool TryBuildCatalogUrl(out string url, out string error)
    {
        url = string.Empty;
        error = string.Empty;
        string baseUrl = string.IsNullOrWhiteSpace(apiBaseUrl) ? string.Empty : apiBaseUrl.Trim().TrimEnd('/');
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out Uri baseUri) || !IsSecureOrAllowedLoopback(baseUri))
        {
            error = "apiBaseUrl 必须为 HTTPS URL；仅开发环境可启用 loopback HTTP。";
            return false;
        }

        string path = string.IsNullOrWhiteSpace(catalogEndpoint) ? "/api/v1/fighters/catalog" : catalogEndpoint.Trim();
        if (!path.StartsWith("/", StringComparison.Ordinal))
            path = "/" + path;
        url = baseUrl + path;
        return true;
    }

    private bool IsSecureOrAllowedLoopback(Uri uri)
    {
        if (uri == null)
            return false;
        if (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.OrdinalIgnoreCase))
            return true;
        return allowInsecureLoopbackForDevelopment &&
            string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.OrdinalIgnoreCase) && uri.IsLoopback;
    }

    private static bool ContainsSubscriptionRequired(string body)
    {
        if (string.IsNullOrEmpty(body))
            return false;
        try
        {
            ForwardStrikeRemoteApiError apiError = JsonUtility.FromJson<ForwardStrikeRemoteApiError>(body);
            if (apiError != null && string.Equals(apiError.code, "subscription_required", StringComparison.OrdinalIgnoreCase))
                return true;
        }
        catch
        {
            // Fall back to recognizing the documented error code in older server responses.
        }
        return body.IndexOf("subscription_required", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static ForwardStrikeRemoteFighterMetadata FindFighter(
        ForwardStrikeRemoteFighterMetadata[] fighters,
        string fighterId)
    {
        if (fighters == null)
            return null;
        for (int i = 0; i < fighters.Length; i++)
        {
            ForwardStrikeRemoteFighterMetadata fighter = fighters[i];
            if (fighter != null && string.Equals(fighter.fighterId, fighterId, StringComparison.OrdinalIgnoreCase))
                return fighter;
        }
        return null;
    }

    private static List<ForwardStrikeRemoteFighterMetadata> GetEntitledFighters(
        ForwardStrikeFighterCatalogResponseEnvelope envelope)
    {
        List<ForwardStrikeRemoteFighterMetadata> result = new List<ForwardStrikeRemoteFighterMetadata>();
        if (envelope == null || envelope.fighters == null)
            return result;
        for (int i = 0; i < envelope.fighters.Length; i++)
        {
            ForwardStrikeRemoteFighterMetadata fighter = envelope.fighters[i];
            if (fighter != null && fighter.isEntitled)
                result.Add(fighter);
        }
        return result;
    }

    private static bool IsClientVersionSupported(string minimumVersion, out string error)
    {
        error = string.Empty;
        if (string.IsNullOrWhiteSpace(minimumVersion))
            return true;
        if (!Version.TryParse(minimumVersion.Trim(), out Version required) ||
            !Version.TryParse(Application.version, out Version current))
        {
            error = "无法解析客户端版本或最低版本配置。";
            return false;
        }
        if (current < required)
        {
            error = "此 Fighter 要求客户端版本 " + required + " 或更高；当前版本为 " + current + "。";
            return false;
        }
        return true;
    }

    private void FailSwitch(ForwardStrikeFighterGroupController group, string fighterId, string message)
    {
        if (group != null)
            group.AbortRemoteSwitch();
        Report(fighterId, ForwardStrikeRemoteFighterLoadStage.Failed, 0f, 0, 0,
            string.IsNullOrWhiteSpace(message) ? "远程 Fighter 加载失败。" : message);
    }

    private void Report(
        string fighterId,
        ForwardStrikeRemoteFighterLoadStage stage,
        float progress,
        long downloadedBytes,
        long totalBytes,
        string message)
    {
        ForwardStrikeRemoteFighterProgress report = new ForwardStrikeRemoteFighterProgress(
            fighterId, stage, progress, downloadedBytes, totalBytes, message);
        if (logProgress)
            Debug.Log("[RemoteFighter] " + stage + " " + report.progress.ToString("P0") + " " + message, this);
        ProgressChanged?.Invoke(report);
    }

    private static string FormatBytes(long bytes)
    {
        double value = Math.Max(0L, bytes);
        string[] units = { "B", "KB", "MB", "GB" };
        int unit = 0;
        while (value >= 1024d && unit < units.Length - 1)
        {
            value /= 1024d;
            unit++;
        }
        return value.ToString(unit == 0 ? "0" : "0.0", CultureInfo.InvariantCulture) + " " + units[unit];
    }

    private static ForwardStrikeRemoteFighterCatalog ToPublicCatalog(
        ForwardStrikeFighterCatalogResponseEnvelope envelope)
    {
        return new ForwardStrikeRemoteFighterCatalog
        {
            schemaVersion = envelope.schemaVersion,
            catalogRevision = envelope.catalogRevision,
            expiresAtUtc = envelope.expiresAtUtc,
            fighters = envelope.fighters ?? new ForwardStrikeRemoteFighterMetadata[0]
        };
    }
}
