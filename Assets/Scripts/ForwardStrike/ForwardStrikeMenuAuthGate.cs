using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.Networking;
using UnityEngine.UI;

public enum ForwardStrikeSubscriptionTestMode
{
    Server,
    LocalSuccess,
    LocalTimeout
}

/// <summary>
/// Menu 启动认证闸门：
/// 1. 无本地凭证：显示注册 UI；
/// 2. Token 有效且订阅有效：显示 Menu 主界面；
/// 3. Token 有效但订阅过期：不进入主界面，显示登录 UI 和订阅过期提示；
/// 4. Token 无效：清除凭证并显示登录 UI。
/// </summary>
public sealed class ForwardStrikeMenuAuthGate : MonoBehaviour
{
    private const string ExpiredMessage = "订阅已过期，请续订后继续使用。";

    [Header("认证 UI")]
    [SerializeField] private GameObject signUpList;
    [Tooltip("场景中的登录面板。对象名称可能是 SignIpList。")]
    [SerializeField] private GameObject signInList;
    [Tooltip("登录成功且订阅有效后显示的 Menu 主界面，例如 Articles。")]
    [SerializeField] private GameObject mainMenu;
    [Tooltip("认证成功后才开始加载文章集合和搜索数据的文章选择器。")]
    [SerializeField] private MenuArticleCollectionSelector menuArticleCollectionSelector;
    [Tooltip("认证成功进入主菜单时刷新 Logout 用户统计。")]
    [SerializeField] private ForwardStrikeUserStatisticsPresenter userStatisticsPresenter;
    [Tooltip("认证成功进入主菜单时后台检查菜单背景。")]
    [SerializeField] private ForwardStrikeMenuBackgroundPresenter menuBackgroundPresenter;
    [Tooltip("预先制作的注册、登录和订阅反馈 UI 控制器。")]
    [SerializeField] private ForwardStrikeAuthFeedbackPresenter authFeedbackPresenter;

    [Header("界面切换按钮")]
    [Tooltip("注册界面左侧‘登录’按钮上实际带有 Button 组件的对象。")]
    [SerializeField] private Button openLoginButton;
    [Tooltip("登录界面左侧‘注册’按钮上实际带有 Button 组件的对象。")]
    [SerializeField] private Button openRegisterButton;
    [Header("注册表单输入")]
    [Tooltip("注册表单中的手机号输入框。")]
    [SerializeField] private TMP_InputField registrationPhoneInput;
    [Tooltip("注册表单中的邮箱输入框。")]
    [SerializeField] private TMP_InputField registrationEmailInput;
    [Tooltip("注册表单中的密码输入框。")]
    [SerializeField] private TMP_InputField registrationPasswordInput;

    [Header("登录表单输入")]
    [Tooltip("登录表单中的会员名或邮箱输入框。")]
    [SerializeField] private TMP_InputField loginAccountInput;
    [Tooltip("登录表单中的密码输入框。")]
    [SerializeField] private TMP_InputField loginPasswordInput;

    [Header("认证业务按钮")]
    [Tooltip("注册表单中的‘注册并订阅’按钮。")]
    [SerializeField] private Button registerAndSubscribeButton;
    [Tooltip("登录表单中的‘登录’按钮。")]
    [SerializeField] private Button loginButton;
    [Tooltip("登录表单中的‘订阅’按钮。")]
    [SerializeField] private Button loginSubscriptionButton;
    [Tooltip("登录表单中的‘忘记密码’按钮。")]
    [SerializeField] private Button forgotPasswordButton;
    [Tooltip("主菜单中的退出登录按钮。")]
    [SerializeField] private Button logoutButton;

    [Header("订阅等待")]
    [SerializeField] private string apiBaseUrl = "https://api.crazykeyboard.cn";
    [Tooltip("注册成功后打开的服务器订阅网页地址。")]
    [SerializeField] private string checkoutUrl;
    [Tooltip("服务器查询订阅状态的接口地址。")]
    [SerializeField] private string subscriptionStatusUrl;
    [SerializeField] private ForwardStrikeSubscriptionTestMode subscriptionTestMode = ForwardStrikeSubscriptionTestMode.LocalSuccess;
    [SerializeField] private float subscriptionTimeoutSeconds = 120f;
    [SerializeField] private float subscriptionCheckIntervalSeconds = 2f;
    [SerializeField] private float localSuccessDelaySeconds = 5f;
    [Tooltip("等待支付确认时显示的转圈 UI。初始应关闭。")]
    [SerializeField] private GameObject subscriptionLoadingIndicator;
    [Tooltip("等待支付确认时显示状态文字。")]
    [SerializeField] private TMP_Text subscriptionStatusText;

    [Header("忘记密码")]
    [Tooltip("服务器忘记密码页面地址。服务器完成后在 Inspector 中填写。")]
    [SerializeField] private string forgotPasswordUrl;

    private bool bound;
    private Coroutine subscriptionFlowCoroutine;
    private Coroutine authenticationCoroutine;
    private bool subscriptionWaiting;
    private bool authenticationWaiting;

    [Serializable]
    private sealed class SubscriptionStatusResponse
    {
        public bool isActive;
        public string status;
    }

    [Serializable]
    private sealed class AuthRequest
    {
        public string phone;
        public string email;
        public string password;
        public string account;
    }

    [Serializable]
    private sealed class AuthResponse
    {
        public string token;
        public string expiresAt;
        public AuthUserResponse user;
        public SubscriptionResponse subscription;
    }

    [Serializable]
    private sealed class AuthUserResponse
    {
        public string id;
        public string username;
        public string phone;
        public string email;
    }

    [Serializable]
    private sealed class SubscriptionResponse
    {
        public bool isActive;
        public string status;
        public string startAt;
        public string expireAt;
    }

    private void Awake()
    {
        BindMenuObjects();
        SetPanelState(registerVisible: false, loginVisible: false, mainVisible: false);
    }

    private void Start()
    {
        EvaluateStartupState();
    }

    private void Update()
    {
        if (!subscriptionWaiting || subscriptionLoadingIndicator == null) return;
        RectTransform rect = subscriptionLoadingIndicator.transform as RectTransform;
        if (rect != null) rect.Rotate(0f, 0f, -240f * Time.unscaledDeltaTime);
    }

    private void BindMenuObjects()
    {
        if (bound) return;
        if (signUpList == null || signInList == null || mainMenu == null)
        {
            Debug.LogWarning("[AuthGate] 认证 UI 槽位未完整绑定，请在 Inspector 中绑定注册面板、登录面板和主菜单。", this);
            return;
        }

        if (openLoginButton != null)
        {
            openLoginButton.onClick.RemoveListener(ShowLogin);
            openLoginButton.onClick.AddListener(ShowLogin);
            Debug.Log("[AuthGate] 已绑定 Inspector 槽位：Open Login Button → ShowLogin()。", this);
        }
        else
        {
            Debug.LogWarning("[AuthGate] Open Login Button 槽位为空。", this);
        }

        if (openRegisterButton != null)
        {
            openRegisterButton.onClick.RemoveListener(ShowRegister);
            openRegisterButton.onClick.AddListener(ShowRegister);
            Debug.Log("[AuthGate] 已绑定 Inspector 槽位：Open Register Button → ShowRegister()。", this);
        }
        else
        {
            Debug.LogWarning("[AuthGate] Open Register Button 槽位为空。", this);
        }

        if (registerAndSubscribeButton != null)
        {
            registerAndSubscribeButton.onClick.RemoveListener(SubmitRegistration);
            registerAndSubscribeButton.onClick.AddListener(SubmitRegistration);
            Debug.Log("[AuthGate] 已绑定 Inspector 槽位：Register And Subscribe Button → SubmitRegistration()。", this);
        }
        else Debug.LogWarning("[AuthGate] Register And Subscribe Button 槽位为空。", this);

        if (loginButton != null)
        {
            loginButton.onClick.RemoveListener(SubmitLogin);
            loginButton.onClick.AddListener(SubmitLogin);
            Debug.Log("[AuthGate] 已绑定 Inspector 槽位：Login Button → SubmitLogin()。", this);
        }
        else Debug.LogWarning("[AuthGate] Login Button 槽位为空。", this);

        if (loginSubscriptionButton != null)
        {
            loginSubscriptionButton.onClick.RemoveListener(OpenSubscriptionPage);
            loginSubscriptionButton.onClick.AddListener(OpenSubscriptionPage);
            Debug.Log("[AuthGate] 已绑定 Inspector 槽位：Login Subscription Button → OpenSubscriptionPage()。", this);
        }
        else Debug.LogWarning("[AuthGate] Login Subscription Button 槽位为空。", this);

        if (forgotPasswordButton != null)
        {
            forgotPasswordButton.onClick.RemoveListener(OpenForgotPasswordPage);
            forgotPasswordButton.onClick.AddListener(OpenForgotPasswordPage);
            Debug.Log("[AuthGate] 已绑定 Inspector 槽位：Forgot Password Button → OpenForgotPasswordPage()。", this);
        }
        else Debug.LogWarning("[AuthGate] Forgot Password Button 槽位为空。", this);

        if (logoutButton != null)
        {
            logoutButton.onClick.RemoveListener(Logout);
            logoutButton.onClick.AddListener(Logout);
        }
        bound = true;
    }

    private void EvaluateStartupState()
    {
        if (!bound) return;

        if (!ForwardStrikeAuthSessionStore.HasCredentials)
        {
            Debug.Log("[AuthGate] 没有本地登录凭证，显示注册 UI。", this);
            ShowRegister();
            return;
        }

        authenticationCoroutine = StartCoroutine(ValidateSavedSession());
    }

    /// <summary>
    /// 供正式认证服务在完成服务器验证后调用。
    /// Token 无效时清除凭证；Token 有效但订阅过期时保留凭证并停留在登录/订阅 UI。
    /// </summary>
    public void ApplyServerValidationResult(bool tokenValid, bool subscriptionActive)
    {
        if (!tokenValid)
        {
            ForwardStrikeAuthSessionStore.ClearSession();
            Debug.Log("[AuthGate] 服务器判定 Token 无效，已清除本地凭证并显示登录 UI。", this);
            ShowLogin();
            return;
        }

        ForwardStrikeAuthSessionStore.SetSubscriptionActive(subscriptionActive);
        if (subscriptionActive)
        {
            Debug.Log("[AuthGate] 服务器判定 Token 有效且订阅有效，进入 Menu。", this);
            ShowMainMenu();
        }
        else
        {
            Debug.Log("[AuthGate] 服务器判定 Token 有效但订阅已过期，显示订阅过期 UI。", this);
            ShowSubscriptionExpired();
        }
    }

    public void ShowRegister()
    {
        SetPanelState(registerVisible: true, loginVisible: false, mainVisible: false);
        authFeedbackPresenter?.HideAll();
    }

    public void ShowLogin()
    {
        SetPanelState(registerVisible: false, loginVisible: true, mainVisible: false);
        authFeedbackPresenter?.HideAll();
    }

    public void ShowSubscriptionExpired()
    {
        SetPanelState(registerVisible: false, loginVisible: true, mainVisible: false);
        authFeedbackPresenter?.ShowSubscriptionError();
        Debug.LogWarning("[AuthGate] " + ExpiredMessage, this);
    }

    public void ShowMainMenu()
    {
        SetPanelState(registerVisible: false, loginVisible: false, mainVisible: true);
        authFeedbackPresenter?.HideAll();
        ForwardStrikeUserStatisticsService.EnsureInstance().ConfigureApiBaseUrl(apiBaseUrl);
        if (menuBackgroundPresenter == null)
            menuBackgroundPresenter = FindFirstObjectByType<ForwardStrikeMenuBackgroundPresenter>();
        if (menuBackgroundPresenter != null)
        {
            menuBackgroundPresenter.ConfigureApiBaseUrl(apiBaseUrl);
            menuBackgroundPresenter.CheckInBackground();
        }
        if (userStatisticsPresenter == null)
            userStatisticsPresenter = FindFirstObjectByType<ForwardStrikeUserStatisticsPresenter>();
        if (userStatisticsPresenter != null)
            userStatisticsPresenter.RefreshFromServer();
        if (menuArticleCollectionSelector != null)
        {
            menuArticleCollectionSelector.InitializeAfterAuthentication();
        }
        else
        {
            Debug.LogWarning("[AuthGate] Menu Article Collection Selector 槽位为空，主菜单文章数据不会加载。", this);
        }
    }

    public void Logout()
    {
        ForwardStrikeAuthSessionStore.ClearSession();
        Debug.Log("[AuthGate] 已清除本地登录凭证。", this);
        ShowLogin();
    }

    public void OpenSubscriptionPage()
    {
        if (!ForwardStrikeAuthSessionStore.HasCredentials)
        {
            authFeedbackPresenter?.ShowLoginError();
            Debug.LogWarning("[AuthGate] 请先完成注册或登录。", this);
            return;
        }
        BeginSubscriptionFlow();
    }

    public void OpenForgotPasswordPage()
    {
        if (string.IsNullOrWhiteSpace(forgotPasswordUrl))
        {
            Debug.LogWarning("[AuthGate] Forgot Password Url 尚未配置，暂不打开网页。", this);
            authFeedbackPresenter?.ShowLoginError();
            return;
        }

        Application.OpenURL(forgotPasswordUrl.Trim());
        Debug.Log("[AuthGate] 已打开忘记密码网页。", this);
    }

    public void SubmitRegistration()
    {
        string phone = registrationPhoneInput == null ? string.Empty : registrationPhoneInput.text.Trim();
        string email = registrationEmailInput == null ? string.Empty : registrationEmailInput.text.Trim();
        string password = registrationPasswordInput == null ? string.Empty : registrationPasswordInput.text;
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            authFeedbackPresenter?.ShowSetPasswordFailed();
            Debug.LogWarning("[AuthGate] 注册失败：手机号、邮箱或密码为空。", this);
            return;
        }

        if (password.Length < 8)
        {
            authFeedbackPresenter?.ShowSetPasswordFailed();
            Debug.LogWarning("[AuthGate] 注册失败：密码至少需要 8 个字符。", this);
            return;
        }
        if (authenticationWaiting) return;
        authenticationCoroutine = StartCoroutine(RegisterOnServer(phone, email, password));
    }

    public void SubmitLogin()
    {
        string account = loginAccountInput == null ? string.Empty : loginAccountInput.text.Trim();
        string password = loginPasswordInput == null ? string.Empty : loginPasswordInput.text;
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrEmpty(password))
        {
            authFeedbackPresenter?.ShowLoginError();
            Debug.LogWarning("[AuthGate] 登录失败：账号或密码为空。", this);
            return;
        }
        if (authenticationWaiting) return;
        authenticationCoroutine = StartCoroutine(LoginOnServer(account, password));
    }

    private void SetPanelState(bool registerVisible, bool loginVisible, bool mainVisible)
    {
        if (signUpList != null) signUpList.SetActive(registerVisible);
        if (signInList != null) signInList.SetActive(loginVisible);
        if (mainMenu != null) mainMenu.SetActive(mainVisible);
    }

    private IEnumerator ValidateSavedSession()
    {
        string token = ForwardStrikeAuthSessionStore.AccessToken;
        if (string.IsNullOrWhiteSpace(token))
        {
            ShowRegister();
            yield break;
        }

        string url = BuildApiUrl("/api/auth/me");
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = 15;
            request.SetRequestHeader("Authorization", "Bearer " + token);
            yield return request.SendWebRequest();

            if (request.result != UnityWebRequest.Result.Success || request.responseCode < 200 || request.responseCode >= 300)
            {
                ForwardStrikeAuthSessionStore.ClearSession();
                Debug.LogWarning("[AuthGate] 已保存的服务器 Token 无效，HTTP=" + request.responseCode + "，error=" + request.error, this);
                ShowLogin();
                yield break;
            }

            AuthResponse response = ParseAuthResponse(request.downloadHandler.text);
            if (response == null || string.IsNullOrWhiteSpace(response.token))
            {
                ForwardStrikeAuthSessionStore.ClearSession();
                Debug.LogWarning("[AuthGate] /api/auth/me 响应缺少有效 Token。", this);
                ShowLogin();
                yield break;
            }

            SaveServerSession(response);
            if (IsSubscriptionActive(response.subscription)) ShowMainMenu();
            else ShowSubscriptionExpired();
        }
    }

    private IEnumerator RegisterOnServer(string phone, string email, string password)
    {
        authenticationWaiting = true;
        SetAuthenticationInteractable(false);
        authFeedbackPresenter?.HideAll();

        AuthRequest payload = new AuthRequest { phone = phone, email = email, password = password };
        using (UnityWebRequest request = CreateJsonPost("/api/auth/register", payload))
        {
            yield return request.SendWebRequest();
            AuthResponse response = ParseAuthResponse(request.downloadHandler == null ? string.Empty : request.downloadHandler.text);
            if (IsSuccessful(request) && response != null && !string.IsNullOrWhiteSpace(response.token))
            {
                SaveServerSession(response);
                authFeedbackPresenter?.ShowSignUpSucceed();
                Debug.Log("[AuthGate] 服务器注册成功。", this);
                authenticationWaiting = false;
                SetAuthenticationInteractable(true);
                BeginSubscriptionFlow();
                yield break;
            }

            authenticationWaiting = false;
            SetAuthenticationInteractable(true);
            ShowRegistrationError(request, response);
        }
    }

    private IEnumerator LoginOnServer(string account, string password)
    {
        authenticationWaiting = true;
        SetAuthenticationInteractable(false);
        authFeedbackPresenter?.HideAll();

        AuthRequest payload = new AuthRequest { account = account, password = password };
        using (UnityWebRequest request = CreateJsonPost("/api/auth/login", payload))
        {
            yield return request.SendWebRequest();
            AuthResponse response = ParseAuthResponse(request.downloadHandler == null ? string.Empty : request.downloadHandler.text);
            authenticationWaiting = false;
            SetAuthenticationInteractable(true);

            if (!IsSuccessful(request) || response == null || string.IsNullOrWhiteSpace(response.token))
            {
                authFeedbackPresenter?.ShowLoginError();
                Debug.LogWarning("[AuthGate] 服务器登录失败，HTTP=" + request.responseCode + "，error=" + ExtractServerError(request), this);
                yield break;
            }

            SaveServerSession(response);
            if (IsSubscriptionActive(response.subscription))
            {
                Debug.Log("[AuthGate] 服务器登录成功且订阅有效。", this);
                ShowMainMenu();
            }
            else
            {
                Debug.Log("[AuthGate] 服务器登录成功，但订阅无效。", this);
                ShowSubscriptionExpired();
            }
        }
    }

    private UnityWebRequest CreateJsonPost(string path, AuthRequest payload)
    {
        string json = JsonUtility.ToJson(payload);
        UnityWebRequest request = new UnityWebRequest(BuildApiUrl(path), UnityWebRequest.kHttpVerbPOST);
        request.uploadHandler = new UploadHandlerRaw(System.Text.Encoding.UTF8.GetBytes(json));
        request.downloadHandler = new DownloadHandlerBuffer();
        request.SetRequestHeader("Content-Type", "application/json");
        request.timeout = 20;
        return request;
    }

    private void SaveServerSession(AuthResponse response)
    {
        string userId = response.user == null ? string.Empty : response.user.id;
        string userName = response.user == null ? string.Empty : response.user.username;
        bool subscriptionActive = IsSubscriptionActive(response.subscription);
        ForwardStrikeAuthSessionStore.SaveSession(userId, userName, response.token, string.Empty, subscriptionActive);
    }

    private static bool IsSubscriptionActive(SubscriptionResponse subscription)
    {
        return subscription != null && subscription.isActive;
    }

    private static AuthResponse ParseAuthResponse(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonUtility.FromJson<AuthResponse>(json); }
        catch (Exception) { return null; }
    }

    private static bool IsSuccessful(UnityWebRequest request)
    {
        return request.result == UnityWebRequest.Result.Success && request.responseCode >= 200 && request.responseCode < 300;
    }

    private static string ExtractServerError(UnityWebRequest request)
    {
        string body = request.downloadHandler == null ? string.Empty : request.downloadHandler.text;
        return string.IsNullOrWhiteSpace(body) ? request.error : body;
    }

    private void ShowRegistrationError(UnityWebRequest request, AuthResponse unusedResponse)
    {
        string body = request.downloadHandler == null ? string.Empty : request.downloadHandler.text;
        if (body.IndexOf("password_must_be_at_least_8_characters", StringComparison.OrdinalIgnoreCase) >= 0 ||
            body.IndexOf("invalid_password", StringComparison.OrdinalIgnoreCase) >= 0)
        {
            authFeedbackPresenter?.ShowSetPasswordFailed();
        }
        else
        {
            authFeedbackPresenter?.ShowSignUpFailed();
        }
        Debug.LogWarning("[AuthGate] 服务器注册失败，HTTP=" + request.responseCode + "，error=" + ExtractServerError(request), this);
    }

    private string BuildApiUrl(string path)
    {
        return (apiBaseUrl ?? string.Empty).TrimEnd('/') + "/" + (path ?? string.Empty).TrimStart('/');
    }

    private void BeginSubscriptionFlow()
    {
        if (subscriptionWaiting)
        {
            Debug.Log("[AuthGate] 订阅确认已经在等待中，忽略重复请求。", this);
            return;
        }

        if (!string.IsNullOrWhiteSpace(checkoutUrl))
        {
            Application.OpenURL(checkoutUrl.Trim());
            Debug.Log("[AuthGate] 已打开订阅网页。", this);
        }
        else if (subscriptionTestMode == ForwardStrikeSubscriptionTestMode.Server)
        {
            Debug.LogWarning("[AuthGate] Server 模式未配置 checkoutUrl。", this);
        }

        SetPanelState(registerVisible: true, loginVisible: false, mainVisible: false);
        SetSubscriptionWaiting(true, "正在等待订阅确认...");
        subscriptionFlowCoroutine = StartCoroutine(WaitForSubscriptionConfirmation());
    }

    private IEnumerator WaitForSubscriptionConfirmation()
    {
        float elapsed = 0f;
        while (elapsed < Mathf.Max(1f, subscriptionTimeoutSeconds))
        {
            if (subscriptionTestMode == ForwardStrikeSubscriptionTestMode.LocalSuccess &&
                elapsed >= Mathf.Max(0f, localSuccessDelaySeconds))
            {
                CompleteSubscriptionFlow("本地测试：订阅确认成功。");
                yield break;
            }

            if (subscriptionTestMode == ForwardStrikeSubscriptionTestMode.Server)
            {
                bool active = false;
                yield return QuerySubscriptionStatus(value => active = value);
                if (active)
                {
                    CompleteSubscriptionFlow("服务器已确认订阅成功。");
                    yield break;
                }
            }

            yield return new WaitForSecondsRealtime(Mathf.Max(0.25f, subscriptionCheckIntervalSeconds));
            elapsed += Mathf.Max(0.25f, subscriptionCheckIntervalSeconds);
        }

        subscriptionFlowCoroutine = null;
        SetSubscriptionWaiting(false, string.Empty);
        ShowLogin();
        authFeedbackPresenter?.ShowSubscriptionError();
        Debug.LogWarning("[AuthGate] 订阅确认在限定时间内未返回成功，已切换到登录界面。", this);
    }

    private IEnumerator QuerySubscriptionStatus(Action<bool> completed)
    {
        string url = string.IsNullOrWhiteSpace(subscriptionStatusUrl)
            ? BuildApiUrl("/api/subscription/status")
            : subscriptionStatusUrl.Trim();
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            request.timeout = Mathf.Max(1, Mathf.CeilToInt(subscriptionCheckIntervalSeconds));
            if (!string.IsNullOrWhiteSpace(ForwardStrikeAuthSessionStore.AccessToken))
            {
                request.SetRequestHeader("Authorization", "Bearer " + ForwardStrikeAuthSessionStore.AccessToken);
            }
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("[AuthGate] 查询订阅状态失败：" + request.error, this);
                completed?.Invoke(false);
                yield break;
            }

            SubscriptionStatusResponse response = null;
            try { response = JsonUtility.FromJson<SubscriptionStatusResponse>(request.downloadHandler.text); }
            catch (Exception exception)
            {
                Debug.LogWarning("[AuthGate] 订阅状态响应解析失败：" + exception.Message, this);
            }
            completed?.Invoke(response != null && response.isActive);
        }
    }

    private void CompleteSubscriptionFlow(string message)
    {
        if (subscriptionFlowCoroutine != null)
        {
            StopCoroutine(subscriptionFlowCoroutine);
            subscriptionFlowCoroutine = null;
        }
        ForwardStrikeAuthSessionStore.SetSubscriptionActive(true);
        SetSubscriptionWaiting(false, string.Empty);
        Debug.Log("[AuthGate] " + message, this);
        ShowMainMenu();
    }

    private void SetSubscriptionWaiting(bool waiting, string message)
    {
        subscriptionWaiting = waiting;
        if (subscriptionLoadingIndicator != null) subscriptionLoadingIndicator.SetActive(waiting);
        if (subscriptionStatusText != null)
        {
            subscriptionStatusText.text = message ?? string.Empty;
            subscriptionStatusText.gameObject.SetActive(waiting && !string.IsNullOrWhiteSpace(message));
        }
        if (registerAndSubscribeButton != null) registerAndSubscribeButton.interactable = !waiting;
        if (openLoginButton != null) openLoginButton.interactable = !waiting;
        if (loginButton != null) loginButton.interactable = !waiting;
        if (loginSubscriptionButton != null) loginSubscriptionButton.interactable = !waiting;
        if (registrationPhoneInput != null) registrationPhoneInput.interactable = !waiting;
        if (registrationEmailInput != null) registrationEmailInput.interactable = !waiting;
        if (registrationPasswordInput != null) registrationPasswordInput.interactable = !waiting;
    }

    private void SetAuthenticationInteractable(bool interactable)
    {
        if (registerAndSubscribeButton != null) registerAndSubscribeButton.interactable = interactable;
        if (loginButton != null) loginButton.interactable = interactable;
        if (openLoginButton != null) openLoginButton.interactable = interactable;
        if (openRegisterButton != null) openRegisterButton.interactable = interactable;
        if (registrationPhoneInput != null) registrationPhoneInput.interactable = interactable;
        if (registrationEmailInput != null) registrationEmailInput.interactable = interactable;
        if (registrationPasswordInput != null) registrationPasswordInput.interactable = interactable;
        if (loginAccountInput != null) loginAccountInput.interactable = interactable;
        if (loginPasswordInput != null) loginPasswordInput.interactable = interactable;
    }

    private void OnDestroy()
    {
        if (subscriptionFlowCoroutine != null) StopCoroutine(subscriptionFlowCoroutine);
        if (authenticationCoroutine != null) StopCoroutine(authenticationCoroutine);
    }
}
