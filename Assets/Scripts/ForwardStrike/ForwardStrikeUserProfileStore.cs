using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

[Serializable]
public sealed class ForwardStrikeArticleCompletionStatistic
{
    public string articleId = string.Empty;
    public long completedCount;
}

[Serializable]
public sealed class ForwardStrikeTypingStatistics
{
    public long totalTypedCharacters;
    public long totalCompletedArticles;
    public List<ForwardStrikeArticleCompletionStatistic> articles = new List<ForwardStrikeArticleCompletionStatistic>();
}

[Serializable]
public sealed class ForwardStrikeUserProfile
{
    public string userId = string.Empty;
    public string lastCollectionId = string.Empty;
    public string lastCollectionTitle = string.Empty;
    public List<string> lastCollectionArticleIds = new List<string>();
    public List<ForwardStrikeSelectedArticleEntry> lastSelectedArticles = new List<ForwardStrikeSelectedArticleEntry>();
    public string lastBackgroundId = string.Empty;
    public string lastFighterId = string.Empty;
    public bool narrationEnabled = true;
    public bool attackSoundEnabled = true;
    public bool pinyinEnabled;
    public JudgeDifficulty difficulty = JudgeDifficulty.Normal;
    public int practiceRepetitionsPerArticle = 1;
    public ForwardStrikeTypingStatistics statistics = new ForwardStrikeTypingStatistics();
}

public sealed class ForwardStrikeUserProfileStore : MonoBehaviour
{
    private static ForwardStrikeUserProfileStore instance;
    private const string FileName = "forward-strike-user-profile.json";

    [SerializeField] private ForwardStrikeUserProfile currentProfile = new ForwardStrikeUserProfile();
    private bool loaded;

    public static ForwardStrikeUserProfileStore Instance => instance;
    public ForwardStrikeUserProfile CurrentProfile { get { EnsureLoaded(); return currentProfile; } }
    public string ProfilePath => Path.Combine(Application.persistentDataPath, FileName);

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        Load();
    }

    public void Load()
    {
        if (loaded) return;
        loaded = true;
        if (File.Exists(ProfilePath))
        {
            try
            {
                ForwardStrikeUserProfile loadedProfile = JsonUtility.FromJson<ForwardStrikeUserProfile>(File.ReadAllText(ProfilePath));
                if (loadedProfile != null) currentProfile = loadedProfile;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("ForwardStrikeUserProfileStore：读取用户资料失败，将使用默认资料。" + exception.Message, this);
            }
        }
        if (currentProfile == null) currentProfile = new ForwardStrikeUserProfile();
        if (currentProfile.statistics == null) currentProfile.statistics = new ForwardStrikeTypingStatistics();
        if (currentProfile.statistics.articles == null) currentProfile.statistics.articles = new List<ForwardStrikeArticleCompletionStatistic>();
        currentProfile.practiceRepetitionsPerArticle = Mathf.Clamp(
            currentProfile.practiceRepetitionsPerArticle, 1, 24);
        if (string.IsNullOrWhiteSpace(currentProfile.userId))
        {
            currentProfile.userId = "user_" + Guid.NewGuid().ToString("N");
            Save();
        }
    }

    public void Save()
    {
        EnsureLoaded();
        string temporaryPath = ProfilePath + ".tmp";
        try
        {
            File.WriteAllText(temporaryPath, JsonUtility.ToJson(currentProfile, true));
            if (File.Exists(ProfilePath)) File.Delete(ProfilePath);
            File.Move(temporaryPath, ProfilePath);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("ForwardStrikeUserProfileStore：保存用户资料失败。" + exception.Message, this);
            if (File.Exists(temporaryPath)) File.Delete(temporaryPath);
        }
    }

    public void SetPreferences(string backgroundId, string fighterId, bool narration, bool attackSound, bool pinyin, JudgeDifficulty difficulty)
    {
        EnsureLoaded();
        currentProfile.lastBackgroundId = backgroundId ?? string.Empty;
        currentProfile.lastFighterId = fighterId ?? string.Empty;
        currentProfile.narrationEnabled = narration;
        currentProfile.attackSoundEnabled = attackSound;
        currentProfile.pinyinEnabled = pinyin;
        currentProfile.difficulty = difficulty;
        Save();
    }

    public void SetLastFighterId(string fighterId)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(fighterId)) return;
        currentProfile.lastFighterId = fighterId.Trim();
        Save();
    }

    public void SetLastArticleCollection(string collectionId, string collectionTitle, IList<string> articleIds)
    {
        EnsureLoaded();
        currentProfile.lastCollectionId = collectionId ?? string.Empty;
        currentProfile.lastCollectionTitle = collectionTitle ?? string.Empty;
        currentProfile.lastCollectionArticleIds = articleIds == null
            ? new List<string>()
            : new List<string>(articleIds);
        Save();
    }

    public void SetLastSelectedArticles(string collectionId, string collectionTitle, IList<ForwardStrikeSelectedArticleEntry> entries)
    {
        EnsureLoaded();
        currentProfile.lastCollectionId = collectionId ?? string.Empty;
        currentProfile.lastCollectionTitle = collectionTitle ?? string.Empty;
        currentProfile.lastSelectedArticles = new List<ForwardStrikeSelectedArticleEntry>();
        if (entries != null)
            for (int i = 0; i < entries.Count; i++)
            {
                ForwardStrikeSelectedArticleEntry entry = entries[i];
                if (entry == null || string.IsNullOrWhiteSpace(entry.articleId)) continue;
                currentProfile.lastSelectedArticles.Add(new ForwardStrikeSelectedArticleEntry
                {
                    entryId = string.IsNullOrWhiteSpace(entry.entryId) ? Guid.NewGuid().ToString("N") : entry.entryId,
                    articleId = entry.articleId,
                    practiceCount = Mathf.Clamp(entry.practiceCount <= 0 ? 8 : entry.practiceCount, 1, 24),
                    sourceType = entry.sourceType ?? string.Empty,
                    sourceCollectionId = entry.sourceCollectionId ?? string.Empty,
                    sourceCollectionTitle = entry.sourceCollectionTitle ?? string.Empty
                });
            }
        currentProfile.lastCollectionArticleIds = new List<string>();
        for (int i = 0; i < currentProfile.lastSelectedArticles.Count; i++) currentProfile.lastCollectionArticleIds.Add(currentProfile.lastSelectedArticles[i].articleId);
        Save();
    }

    public void SetPracticeRepetitionsPerArticle(int count)
    {
        EnsureLoaded();
        currentProfile.practiceRepetitionsPerArticle = Mathf.Clamp(count, 1, 24);
        Save();
    }

    public void RecordTypedCharacters(string articleId, int count)
    {
        EnsureLoaded();
        if (count <= 0) return;
        currentProfile.statistics.totalTypedCharacters += count;
        Save();
    }

    public void RecordArticleCompleted(string articleId)
    {
        EnsureLoaded();
        if (string.IsNullOrWhiteSpace(articleId)) return;
        currentProfile.statistics.totalCompletedArticles++;
        ForwardStrikeArticleCompletionStatistic statistic = currentProfile.statistics.articles.Find(item => item != null && item.articleId == articleId);
        if (statistic == null)
        {
            statistic = new ForwardStrikeArticleCompletionStatistic { articleId = articleId };
            currentProfile.statistics.articles.Add(statistic);
        }
        statistic.completedCount++;
        Save();
    }

    private void EnsureLoaded()
    {
        if (!loaded) Load();
    }

    private void OnApplicationPause(bool pauseStatus)
    {
        if (pauseStatus) Save();
    }

    private void OnApplicationQuit()
    {
        Save();
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
