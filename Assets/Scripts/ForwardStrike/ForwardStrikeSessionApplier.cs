using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class ForwardStrikeSessionApplier : MonoBehaviour
{
    [SerializeField] private ForwardStrikeArticleQueueController articleQueueController;
    [SerializeField] private ForwardStrikeRuntimeCoordinator runtimeCoordinator;
    [SerializeField] private ForwardStrikeTypingPageBackgroundController backgroundController;
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [SerializeField] private ForwardStrikePinyinHintController pinyinHintController;
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private bool applyOnStart = true;
    [Header("文章准备 UI（场景中预先制作并隐藏）")]
    [SerializeField] private GameObject loadingErrorPanel;
    [SerializeField] private TMP_Text loadingMessage;
    [SerializeField] private RectTransform loadingSpinner;
    [SerializeField] private Button retryButton;
    [SerializeField] private Button returnToMenuButton;
    [SerializeField] private string returnMenuSceneName = "Menu";
    [SerializeField] private string remoteApiBaseUrl = "https://api.crazykeyboard.cn";
    private bool applied;
    private Coroutine prepareCoroutine;
    private int prepareRequestVersion;
    private ForwardStrikeGameplayController gameplayController;

    public bool IsPreparing { get; private set; }
    public bool HasPreparationError { get; private set; }
    public string LastPreparationError { get; private set; }

    private void Start()
    {
        FindMissingReferences();
        BindPreparationButtons();
        SetGameplayReady(false);
        HidePreparationPanel();
        if (applyOnStart)
        {
            BeginPreparation();
        }
        else
        {
            SetGameplayReady(true);
        }
    }

    private void Update()
    {
        if (IsPreparing && loadingSpinner != null)
        {
            loadingSpinner.Rotate(0f, 0f, -240f * Time.unscaledDeltaTime);
        }
    }

    public void BeginPreparation()
    {
        if (prepareCoroutine != null) StopCoroutine(prepareCoroutine);
        prepareRequestVersion++;
        HasPreparationError = false;
        LastPreparationError = string.Empty;
        ShowLoading("正在准备文章，请稍候…");
        prepareCoroutine = StartCoroutine(PrepareAndApplyCurrentSession(prepareRequestVersion));
    }

    public void RetryPreparation()
    {
        BeginPreparation();
    }

    public void ReturnToMenu()
    {
        prepareRequestVersion++;
        if (prepareCoroutine != null) StopCoroutine(prepareCoroutine);
        prepareCoroutine = null;
        IsPreparing = false;
        audioController?.StopAudioAndClearQueue();
        SetGameplayReady(false);
        Time.timeScale = 1f;
        if (!string.IsNullOrWhiteSpace(returnMenuSceneName))
        {
            SceneManager.LoadScene(returnMenuSceneName.Trim());
        }
    }

    private IEnumerator PrepareAndApplyCurrentSession(int requestVersion)
    {
        FindMissingReferences();
        ForwardStrikeSessionConfig session = ForwardStrikeSessionContext.Instance == null
            ? null : ForwardStrikeSessionContext.Instance.CurrentSession;
        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            ApplyCurrentSession();
            FinishPreparation(requestVersion);
            yield break;
        }

        ForwardStrikeRemoteCatalogService catalogService = FindFirstObjectByType<ForwardStrikeRemoteCatalogService>();
        if (catalogService == null) catalogService = new GameObject("ForwardStrikeRemoteCatalogService").AddComponent<ForwardStrikeRemoteCatalogService>();
        catalogService.ConfigureRemoteServer(remoteApiBaseUrl);
        catalogService.SetAuthorizationToken(ForwardStrikeAuthSessionStore.AccessToken);
        if (FindFirstObjectByType<ForwardStrikeRollingCacheManager>() == null)
        {
            new GameObject("ForwardStrikeRollingCacheManager").AddComponent<ForwardStrikeRollingCacheManager>();
        }
        ForwardStrikeArticleCache cache = ForwardStrikeArticleCache.Instance;
        if (cache == null) cache = new GameObject("ForwardStrikeArticleCache").AddComponent<ForwardStrikeArticleCache>();

        ForwardStrikeRemoteCatalogDocument catalog = null;
        string catalogError = string.Empty;
        yield return catalogService.LoadArticleMetadata(session.articleIds, (value, error) => { catalog = value; catalogError = error; });
        if (requestVersion != prepareRequestVersion) yield break;
        if (catalog == null)
        {
            FailPreparation("文章信息加载失败，请检查网络连接后重试。", catalogError);
            yield break;
        }

        List<SentenceFocusArticleData> articles = null;
        string articleError = string.Empty;
        yield return cache.PrepareArticles(catalog.articles, session.articleIds, (value, error) => { articles = value; articleError = error; });
        if (requestVersion != prepareRequestVersion) yield break;
        if (articles == null || articles.Count == 0)
        {
            FailPreparation("文章内容加载失败，请重试。", articleError);
            yield break;
        }
        if (articleQueueController != null)
        {
            List<int> practiceCounts = new List<int>();
            if (session.selectedArticles != null)
                for (int i = 0; i < session.selectedArticles.Count; i++) practiceCounts.Add(session.selectedArticles[i] == null ? 8 : session.selectedArticles[i].practiceCount);
            articleQueueController.LoadRuntimeArticles(articles, session.currentArticleIndex, practiceCounts);
        }
        ApplyNonArticleSettings(session);
        FinishPreparation(requestVersion);
    }

    private void BindPreparationButtons()
    {
        if (retryButton != null)
        {
            retryButton.onClick.RemoveListener(RetryPreparation);
            retryButton.onClick.AddListener(RetryPreparation);
        }
        if (returnToMenuButton != null)
        {
            returnToMenuButton.onClick.RemoveListener(ReturnToMenu);
            returnToMenuButton.onClick.AddListener(ReturnToMenu);
        }
    }

    private void ShowLoading(string message)
    {
        IsPreparing = true;
        HasPreparationError = false;
        LastPreparationError = string.Empty;
        if (loadingErrorPanel != null) loadingErrorPanel.SetActive(true);
        if (loadingMessage != null) loadingMessage.text = message;
        if (retryButton != null) retryButton.gameObject.SetActive(false);
        if (returnToMenuButton != null) returnToMenuButton.gameObject.SetActive(false);
        SetGameplayReady(false);
    }

    private void FailPreparation(string userMessage, string technicalMessage)
    {
        IsPreparing = false;
        HasPreparationError = true;
        LastPreparationError = technicalMessage ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(technicalMessage))
        {
            Debug.LogError("[SessionApplier] " + technicalMessage, this);
        }
        if (loadingErrorPanel != null) loadingErrorPanel.SetActive(true);
        if (loadingMessage != null) loadingMessage.text = userMessage;
        if (retryButton != null) retryButton.gameObject.SetActive(true);
        if (returnToMenuButton != null) returnToMenuButton.gameObject.SetActive(true);
        SetGameplayReady(false);
        prepareCoroutine = null;
    }

    private void FinishPreparation(int requestVersion)
    {
        if (requestVersion != prepareRequestVersion) return;
        IsPreparing = false;
        HasPreparationError = false;
        LastPreparationError = string.Empty;
        applied = true;
        prepareCoroutine = null;
        HidePreparationPanel();
        SetGameplayReady(true);
    }

    private void HidePreparationPanel()
    {
        if (loadingErrorPanel != null) loadingErrorPanel.SetActive(false);
    }

    private void SetGameplayReady(bool ready)
    {
        if (gameplayController == null)
        {
            gameplayController = FindFirstObjectByType<ForwardStrikeGameplayController>();
        }
        gameplayController?.SetGameplayReady(ready);
    }

    public void ApplyCurrentSession()
    {
        if (applied) return;
        applied = true;
        FindMissingReferences();
        ForwardStrikeSessionConfig session = ForwardStrikeSessionContext.Instance == null
            ? null : ForwardStrikeSessionContext.Instance.CurrentSession;
        ForwardStrikeUserProfile profile = ForwardStrikeUserProfileStore.Instance == null
            ? null : ForwardStrikeUserProfileStore.Instance.CurrentProfile;

        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            if (profile != null) ApplyProfileDefaults(profile);
            return;
        }

        ApplyNonArticleSettings(session);
    }

    private void ApplyNonArticleSettings(ForwardStrikeSessionConfig session)
    {
        if (session == null) return;
        if (runtimeCoordinator != null) runtimeCoordinator.SetDifficulty(session.difficulty);
        if (pinyinHintController != null) pinyinHintController.SetPinyinVisible(session.pinyinEnabled);
        if (audioController != null) audioController.SetAudioEnabled(session.narrationEnabled);
        if (fighterGroupController != null)
        {
            fighterGroupController.SetAttackSoundEnabled(session.attackSoundEnabled);
            string fighterId = ResolveFighterId(session.fighterId);
            if (!string.IsNullOrWhiteSpace(fighterId)) fighterGroupController.SelectFighterById(fighterId);
        }
        if (backgroundController != null && !string.IsNullOrWhiteSpace(session.backgroundId)) backgroundController.ApplyBackgroundById(session.backgroundId);
    }

    private void ApplyProfileDefaults(ForwardStrikeUserProfile profile)
    {
        if (runtimeCoordinator != null) runtimeCoordinator.SetDifficulty(profile.difficulty);
        if (pinyinHintController != null) pinyinHintController.SetPinyinVisible(profile.pinyinEnabled);
        if (audioController != null) audioController.SetAudioEnabled(profile.narrationEnabled);
        if (fighterGroupController != null)
        {
            fighterGroupController.SetAttackSoundEnabled(profile.attackSoundEnabled);
            string fighterId = ResolveFighterId(profile.lastFighterId);
            if (!string.IsNullOrWhiteSpace(fighterId)) fighterGroupController.SelectFighterById(fighterId);
        }
        if (backgroundController != null && !string.IsNullOrWhiteSpace(profile.lastBackgroundId)) backgroundController.ApplyBackgroundById(profile.lastBackgroundId);
    }

    private string ResolveFighterId(string requestedFighterId)
    {
        if (!string.IsNullOrWhiteSpace(requestedFighterId)) return requestedFighterId.Trim();
        ForwardStrikeUserProfile profile = ForwardStrikeUserProfileStore.Instance == null
            ? null : ForwardStrikeUserProfileStore.Instance.CurrentProfile;
        if (profile != null && !string.IsNullOrWhiteSpace(profile.lastFighterId))
            return profile.lastFighterId.Trim();
        return fighterGroupController == null
            ? ForwardStrikeFighterGroupController.BuiltInDefaultFighterId
            : fighterGroupController.DefaultFighterId;
    }

    private void FindMissingReferences()
    {
        if (articleQueueController == null) articleQueueController = FindFirstObjectByType<ForwardStrikeArticleQueueController>();
        if (runtimeCoordinator == null) runtimeCoordinator = FindFirstObjectByType<ForwardStrikeRuntimeCoordinator>();
        if (backgroundController == null) backgroundController = FindFirstObjectByType<ForwardStrikeTypingPageBackgroundController>();
        if (fighterGroupController == null) fighterGroupController = FindFirstObjectByType<ForwardStrikeFighterGroupController>();
        if (pinyinHintController == null) pinyinHintController = FindFirstObjectByType<ForwardStrikePinyinHintController>();
        if (audioController == null) audioController = FindFirstObjectByType<SentenceFocusAudioController>();
        if (gameplayController == null) gameplayController = FindFirstObjectByType<ForwardStrikeGameplayController>();
    }
}
