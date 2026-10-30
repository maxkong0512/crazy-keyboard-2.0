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
    private const string LocalAccountPhoneKey = "forward-strike.auth.local-test-phone";
    private const string LocalAccountEmailKey = "forward-strike.auth.local-test-email";
    private const string LocalAccountPasswordKey = "forward-strike.auth.local-test-password";

    [Header("认证 UI")]
    [SerializeField] private GameObject signUpList;
    [Tooltip("场景中的登录面板。对象名称可能是 SignIpList。")]
    [SerializeField] private GameObject signInList;
    [Tooltip("登录成功且订阅有效后显示的 Menu 主界面，例如 Articles。")]
    [SerializeField] private GameObject mainMenu;
    [Tooltip("认证成功后才开始加载文章集合和搜索数据的文章选择器。")]
    [SerializeField] private MenuArticleCollectionSelector menuArticleCollectionSelector;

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

    [Header("订阅等待")]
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
    private TMP_Text statusText;
    private Coroutine subscriptionFlowCoroutine;
    private bool subscriptionWaiting;

    [Serializable]
    private sealed class SubscriptionStatusResponse
    {
        public bool success;
        public bool subscriptionActive;
    }

    private void Awake()
    {
        BindMenuObjects();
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

        // 当前尚未接入服务器 API。Token 是否有效由服务器验证后写回本地状态；
        // 本地存在凭证时先按“Token 有效”处理，再严格检查订阅状态。
        if (ForwardStrikeAuthSessionStore.SubscriptionActive)
        {
            Debug.Log("[AuthGate] Token 有效且订阅有效，显示 Menu 主界面。", this);
            ShowMainMenu();
        }
        else
        {
            Debug.Log("[AuthGate] Token 有效但订阅已过期，显示登录 UI 和过期提示。", this);
            ShowSubscriptionExpired();
        }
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
        SetStatusMessage(string.Empty);
    }

    public void ShowLogin()
    {
        SetPanelState(registerVisible: false, loginVisible: true, mainVisible: false);
        SetStatusMessage(string.Empty);
    }

    public void ShowSubscriptionExpired()
    {
        SetPanelState(registerVisible: false, loginVisible: true, mainVisible: false);
        SetStatusMessage(ExpiredMessage);
    }

    public void ShowMainMenu()
    {
        SetPanelState(registerVisible: false, loginVisible: false, mainVisible: true);
        SetStatusMessage(string.Empty);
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
            SetStatusMessage("请先完成注册或登录。");
            return;
        }
        BeginSubscriptionFlow();
    }

    public void OpenForgotPasswordPage()
    {
        if (string.IsNullOrWhiteSpace(forgotPasswordUrl))
        {
            Debug.LogWarning("[AuthGate] Forgot Password Url 尚未配置，暂不打开网页。", this);
            SetStatusMessage("忘记密码功能尚未配置，请稍后重试。");
            return;
        }

        Application.OpenURL(forgotPasswordUrl.Trim());
        Debug.Log("[AuthGate] 已打开忘记密码网页。", this);
    }

    /// <summary>
    /// 本地测试用注册流程。正式版本应改为调用服务器注册接口，不应在本地保存明文密码。
    /// </summary>
    public void SubmitRegistration()
    {
        string phone = registrationPhoneInput == null ? string.Empty : registrationPhoneInput.text.Trim();
        string email = registrationEmailInput == null ? string.Empty : registrationEmailInput.text.Trim();
        string password = registrationPasswordInput == null ? string.Empty : registrationPasswordInput.text;
        if (string.IsNullOrWhiteSpace(phone) || string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            SetStatusMessage("请输入手机号、邮箱和密码。");
            Debug.LogWarning("[AuthGate] 注册失败：手机号、邮箱或密码为空。", this);
            return;
        }

        PlayerPrefs.SetString(LocalAccountPhoneKey, phone);
        PlayerPrefs.SetString(LocalAccountEmailKey, email);
        PlayerPrefs.SetString(LocalAccountPasswordKey, password);
        PlayerPrefs.Save();
        ForwardStrikeAuthSessionStore.SaveSession(phone, email, "local-test-token", string.Empty, false);
        Debug.Log("[AuthGate] 本地测试注册成功，当前订阅状态为未订阅。", this);
        BeginSubscriptionFlow();
    }

    /// <summary>
    /// 本地测试用登录流程。正式版本应改为调用服务器登录和订阅验证接口。
    /// </summary>
    public void SubmitLogin()
    {
        string account = loginAccountInput == null ? string.Empty : loginAccountInput.text.Trim();
        string password = loginPasswordInput == null ? string.Empty : loginPasswordInput.text;
        string savedPhone = PlayerPrefs.GetString(LocalAccountPhoneKey, string.Empty);
        string savedEmail = PlayerPrefs.GetString(LocalAccountEmailKey, string.Empty);
        string savedPassword = PlayerPrefs.GetString(LocalAccountPasswordKey, string.Empty);
        if (string.IsNullOrWhiteSpace(account) || string.IsNullOrEmpty(password))
        {
            SetStatusMessage("请输入会员名或邮箱和密码。");
            Debug.LogWarning("[AuthGate] 登录失败：账号或密码为空。", this);
            return;
        }

        bool accountMatches = string.Equals(account, savedPhone, System.StringComparison.OrdinalIgnoreCase) ||
                              string.Equals(account, savedEmail, System.StringComparison.OrdinalIgnoreCase);
        if (!accountMatches || password != savedPassword)
        {
            SetStatusMessage("账号或密码不正确。");
            Debug.LogWarning("[AuthGate] 本地测试登录失败：账号或密码不匹配。", this);
            return;
        }

        ForwardStrikeAuthSessionStore.SaveSession(savedPhone, savedEmail, "local-test-token", string.Empty,
            ForwardStrikeAuthSessionStore.SubscriptionActive);
        Debug.Log("[AuthGate] 本地测试登录成功。", this);
        if (ForwardStrikeAuthSessionStore.SubscriptionActive)
        {
            ShowMainMenu();
        }
        else
        {
            ShowSubscriptionExpired();
            SetStatusMessage("登录成功，但当前订阅已过期，请先订阅。");
        }
    }

    private void SetPanelState(bool registerVisible, bool loginVisible, bool mainVisible)
    {
        if (signUpList != null) signUpList.SetActive(registerVisible);
        if (signInList != null) signInList.SetActive(loginVisible);
        if (mainMenu != null) mainMenu.SetActive(mainVisible);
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
        SetStatusMessage("订阅确认超时，请登录后重试。");
        Debug.LogWarning("[AuthGate] 订阅确认在限定时间内未返回成功，已切换到登录界面。", this);
    }

    private IEnumerator QuerySubscriptionStatus(Action<bool> completed)
    {
        if (string.IsNullOrWhiteSpace(subscriptionStatusUrl))
        {
            Debug.LogWarning("[AuthGate] Server 模式未配置 subscriptionStatusUrl。", this);
            completed?.Invoke(false);
            yield break;
        }

        using (UnityWebRequest request = UnityWebRequest.Get(subscriptionStatusUrl.Trim()))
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
            completed?.Invoke(response != null && response.success && response.subscriptionActive);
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
        if (registrationPhoneInput != null) registrationPhoneInput.interactable = !waiting;
        if (registrationEmailInput != null) registrationEmailInput.interactable = !waiting;
        if (registrationPasswordInput != null) registrationPasswordInput.interactable = !waiting;
    }

    private void SetStatusMessage(string message)
    {
        if (statusText == null)
        {
            GameObject host = signInList != null ? signInList : signUpList;
            if (host != null)
            {
                GameObject messageObject = new GameObject("AuthStatusMessage");
                messageObject.transform.SetParent(host.transform, false);
                RectTransform rect = messageObject.AddComponent<RectTransform>();
                rect.anchorMin = new Vector2(0.5f, 0f);
                rect.anchorMax = new Vector2(0.5f, 0f);
                rect.pivot = new Vector2(0.5f, 0.5f);
                rect.anchoredPosition = new Vector2(0f, 80f);
                rect.sizeDelta = new Vector2(800f, 70f);
                statusText = messageObject.AddComponent<TextMeshProUGUI>();
                statusText.alignment = TextAlignmentOptions.Center;
                statusText.fontSize = 28f;
                statusText.color = new Color(0.85f, 0.2f, 0.2f, 1f);
                statusText.raycastTarget = false;
            }
        }
        if (statusText != null)
        {
            statusText.text = message ?? string.Empty;
            statusText.gameObject.SetActive(!string.IsNullOrWhiteSpace(message));
        }
    }

    private void OnDestroy()
    {
        if (subscriptionFlowCoroutine != null) StopCoroutine(subscriptionFlowCoroutine);
        if (statusText != null) statusText = null;
    }
}
