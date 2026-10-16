using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public sealed class ForwardStrikeSessionApplier : MonoBehaviour
{
    [SerializeField] private ForwardStrikeArticleQueueController articleQueueController;
    [SerializeField] private ForwardStrikeRuntimeCoordinator runtimeCoordinator;
    [SerializeField] private ForwardStrikeTypingModeController typingModeController;
    [SerializeField] private ForwardStrikeTypingPageBackgroundController backgroundController;
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [SerializeField] private ForwardStrikePinyinHintController pinyinHintController;
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private bool applyOnStart = true;
    private bool applied;

    private void Start()
    {
        if (applyOnStart) StartCoroutine(PrepareAndApplyCurrentSession());
    }

    private IEnumerator PrepareAndApplyCurrentSession()
    {
        FindMissingReferences();
        ForwardStrikeSessionConfig session = ForwardStrikeSessionContext.Instance == null
            ? null : ForwardStrikeSessionContext.Instance.CurrentSession;
        if (session == null || session.articleIds == null || session.articleIds.Count == 0)
        {
            ApplyCurrentSession();
            yield break;
        }

        ForwardStrikeRemoteCatalogService catalogService = FindFirstObjectByType<ForwardStrikeRemoteCatalogService>();
        if (catalogService == null) catalogService = new GameObject("ForwardStrikeRemoteCatalogService").AddComponent<ForwardStrikeRemoteCatalogService>();
        ForwardStrikeArticleCache cache = ForwardStrikeArticleCache.Instance;
        if (cache == null) cache = new GameObject("ForwardStrikeArticleCache").AddComponent<ForwardStrikeArticleCache>();

        ForwardStrikeRemoteCatalogDocument catalog = null;
        string catalogError = string.Empty;
        yield return catalogService.LoadCatalog((value, error) => { catalog = value; catalogError = error; });
        if (catalog == null)
        {
            Debug.LogError(catalogError, this);
            yield break;
        }

        List<SentenceFocusArticleData> articles = null;
        string articleError = string.Empty;
        yield return cache.PrepareArticles(catalog.articles, session.articleIds, (value, error) => { articles = value; articleError = error; });
        if (articles == null || articles.Count == 0)
        {
            Debug.LogError(articleError, this);
            yield break;
        }
        if (articleQueueController != null) articleQueueController.LoadRuntimeArticles(articles, session.currentArticleIndex);
        ApplyNonArticleSettings(session);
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
        if (typingModeController != null) typingModeController.SetPlayMode(session.playMode);
        if (pinyinHintController != null) pinyinHintController.SetPinyinVisible(session.pinyinEnabled);
        if (audioController != null) audioController.SetAudioEnabled(session.narrationEnabled);
        if (fighterGroupController != null)
        {
            fighterGroupController.SetAttackSoundEnabled(session.attackSoundEnabled);
            if (!string.IsNullOrWhiteSpace(session.fighterId)) fighterGroupController.SelectFighterById(session.fighterId);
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
            if (!string.IsNullOrWhiteSpace(profile.lastFighterId)) fighterGroupController.SelectFighterById(profile.lastFighterId);
        }
        if (backgroundController != null && !string.IsNullOrWhiteSpace(profile.lastBackgroundId)) backgroundController.ApplyBackgroundById(profile.lastBackgroundId);
    }

    private void FindMissingReferences()
    {
        if (articleQueueController == null) articleQueueController = FindFirstObjectByType<ForwardStrikeArticleQueueController>();
        if (runtimeCoordinator == null) runtimeCoordinator = FindFirstObjectByType<ForwardStrikeRuntimeCoordinator>();
        if (typingModeController == null) typingModeController = FindFirstObjectByType<ForwardStrikeTypingModeController>();
        if (backgroundController == null) backgroundController = FindFirstObjectByType<ForwardStrikeTypingPageBackgroundController>();
        if (fighterGroupController == null) fighterGroupController = FindFirstObjectByType<ForwardStrikeFighterGroupController>();
        if (pinyinHintController == null) pinyinHintController = FindFirstObjectByType<ForwardStrikePinyinHintController>();
        if (audioController == null) audioController = FindFirstObjectByType<SentenceFocusAudioController>();
    }
}
