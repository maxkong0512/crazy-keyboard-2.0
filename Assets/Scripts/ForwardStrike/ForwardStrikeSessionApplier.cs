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
        if (applyOnStart) ApplyCurrentSession();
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

        if (articleQueueController != null) articleQueueController.LoadRuntimeArticleIds(session.articleIds, session.currentArticleIndex);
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
