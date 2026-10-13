using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// 打字页面底部 ControlBoard 的统一按钮入口。
/// 核心业务仍由现有队列、ForwardStrike、音频和主题组件执行。
/// </summary>
public sealed class ControlBoard : MonoBehaviour
{
    [Header("文章")]
    [SerializeField] private ForwardStrikeArticleQueueController articleQueueController;
    [SerializeField] private ForwardStrikeRuntimeCoordinator forwardStrikeCoordinator;

    [Header("页面控制")]
    [SerializeField] private ForwardStrikeGameplayController forwardStrikeGameplayController;
    [SerializeField] private ForwardStrikeTypingModeController typingModeController;
    [SerializeField] private ForwardStrikePinyinHintController pinyinHintController;
    [SerializeField] private ForwardStrikeInputController forwardStrikeInputController;

    [Header("难度、音频与角色")]
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private ForwardStrikeFighterGroupController fighterGroupController;
    [SerializeField] private ForwardStrikeTypingPageBackgroundController backgroundController;
    [SerializeField] private ForwardStrikeUserProfileStore profileStore;

    [Header("返回主菜单")]
    [SerializeField] private string mainMenuSceneName;

    private bool soundEnabled = true;
    private int difficultyIndex;

    private static readonly JudgeDifficulty[] Difficulties =
    {
        JudgeDifficulty.Easy,
        JudgeDifficulty.Normal,
        JudgeDifficulty.Hard
    };

    private void Awake()
    {
        EnsureSessionServices();
        FindMissingReferences();
        if (profileStore != null)
        {
            soundEnabled = profileStore.CurrentProfile.attackSoundEnabled;
        }
        difficultyIndex = FindDifficultyIndex(
            forwardStrikeCoordinator != null
                ? forwardStrikeCoordinator.CurrentDifficulty
                : JudgeDifficulty.Normal);
        ApplySoundEnabled(soundEnabled);
    }

    public void RequestPreviousArticle()
    {
        if (articleQueueController != null)
        {
            articleQueueController.RequestPreviousArticle();
        }
    }

    public void RequestNextArticle()
    {
        if (articleQueueController != null)
        {
            articleQueueController.RequestNextArticle();
        }
    }

    public void ToggleGameplay()
    {
        if (forwardStrikeGameplayController != null)
        {
            forwardStrikeGameplayController.ToggleGameplay();
        }
    }

    public void ToggleTypingMode()
    {
        if (typingModeController != null)
        {
            typingModeController.CyclePlayMode();
            SaveUserPreferences();
        }
    }

    public void TogglePinyin()
    {
        if (pinyinHintController != null)
        {
            pinyinHintController.TogglePinyin();
            SaveUserPreferences();
        }
    }

    public void ToggleDifficulty()
    {
        difficultyIndex = (difficultyIndex + 1) % Difficulties.Length;
        if (forwardStrikeCoordinator != null)
        {
            forwardStrikeCoordinator.SetDifficulty(Difficulties[difficultyIndex]);
            SaveUserPreferences();
        }
    }

    public void ToggleNarration()
    {
        if (audioController != null)
        {
            audioController.ToggleAudio();
            SaveUserPreferences();
        }
    }

    public void ToggleAttackSound()
    {
        soundEnabled = !soundEnabled;
        ApplySoundEnabled(soundEnabled);
        SaveUserPreferences();
    }

    public void SwitchNextFighter()
    {
        if (fighterGroupController != null)
        {
            fighterGroupController.SwitchToNextFighter();
            SaveUserPreferences();
        }
    }

    public void SwitchNextBackground()
    {
        if (backgroundController != null)
        {
            backgroundController.ApplyNextBackground();
            SaveUserPreferences();
        }
    }

    public void ReturnToMainMenu()
    {
        if (audioController != null)
        {
            audioController.SetAudioEnabled(false);
        }
        if (fighterGroupController != null)
        {
            fighterGroupController.ResetCurrentFighterToIdle();
        }
        if (forwardStrikeInputController != null)
        {
            forwardStrikeInputController.ClearInput();
        }
        SaveUserPreferences();

        Time.timeScale = 1f;
        if (!string.IsNullOrWhiteSpace(mainMenuSceneName))
        {
            SceneManager.LoadScene(mainMenuSceneName.Trim());
        }
    }

    private void ApplySoundEnabled(bool enabled)
    {
        if (fighterGroupController != null)
        {
            fighterGroupController.SetAttackSoundEnabled(enabled);
        }
    }

    private void FindMissingReferences()
    {
        if (articleQueueController == null) articleQueueController = FindFirstObjectByType<ForwardStrikeArticleQueueController>();
        if (forwardStrikeCoordinator == null) forwardStrikeCoordinator = FindFirstObjectByType<ForwardStrikeRuntimeCoordinator>();
        if (forwardStrikeGameplayController == null) forwardStrikeGameplayController = FindFirstObjectByType<ForwardStrikeGameplayController>();
        if (typingModeController == null) typingModeController = FindFirstObjectByType<ForwardStrikeTypingModeController>();
        if (pinyinHintController == null) pinyinHintController = FindFirstObjectByType<ForwardStrikePinyinHintController>();
        if (forwardStrikeInputController == null) forwardStrikeInputController = FindFirstObjectByType<ForwardStrikeInputController>();
        if (audioController == null) audioController = FindFirstObjectByType<SentenceFocusAudioController>();
        if (fighterGroupController == null) fighterGroupController = FindFirstObjectByType<ForwardStrikeFighterGroupController>();
        if (backgroundController == null) backgroundController = FindFirstObjectByType<ForwardStrikeTypingPageBackgroundController>();
        if (profileStore == null) profileStore = FindFirstObjectByType<ForwardStrikeUserProfileStore>();
    }

    private void EnsureSessionServices()
    {
        if (FindFirstObjectByType<ForwardStrikeSessionContext>() == null)
        {
            new GameObject("ForwardStrikeSessionContext").AddComponent<ForwardStrikeSessionContext>();
        }
        if (FindFirstObjectByType<ForwardStrikeUserProfileStore>() == null)
        {
            new GameObject("ForwardStrikeUserProfileStore").AddComponent<ForwardStrikeUserProfileStore>();
        }
        if (FindFirstObjectByType<ForwardStrikeSessionApplier>() == null)
        {
            new GameObject("ForwardStrikeSessionApplier").AddComponent<ForwardStrikeSessionApplier>();
        }
    }

    private void SaveUserPreferences()
    {
        if (profileStore == null) profileStore = FindFirstObjectByType<ForwardStrikeUserProfileStore>();
        if (profileStore == null) return;
        profileStore.SetPreferences(
            backgroundController == null ? string.Empty : backgroundController.CurrentBackgroundId,
            fighterGroupController == null ? string.Empty : fighterGroupController.CurrentFighterId,
            audioController == null || audioController.IsAudioEnabled,
            soundEnabled,
            pinyinHintController != null && pinyinHintController.IsPinyinVisible,
            forwardStrikeCoordinator == null ? JudgeDifficulty.Normal : forwardStrikeCoordinator.CurrentDifficulty);
    }

    private static int FindDifficultyIndex(JudgeDifficulty difficulty)
    {
        for (int i = 0; i < Difficulties.Length; i++)
        {
            if (Difficulties[i] == difficulty) return i;
        }
        return 1;
    }
}
