using System;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class ForwardStrikeSelectedArticleEntry
{
    public string entryId = string.Empty;
    public string articleId = string.Empty;
    public int practiceCount = 8;
    public string sourceType = string.Empty;
    public string sourceCollectionId = string.Empty;
    public string sourceCollectionTitle = string.Empty;
}

[Serializable]
public sealed class ForwardStrikeSessionConfig
{
    public string userId = string.Empty;
    public string collectionId = string.Empty;
    public List<string> articleIds = new List<string>();
    public List<ForwardStrikeSelectedArticleEntry> selectedArticles = new List<ForwardStrikeSelectedArticleEntry>();
    public int currentArticleIndex;
    public string backgroundId = string.Empty;
    public string fighterId = string.Empty;
    public bool narrationEnabled = true;
    public bool attackSoundEnabled = true;
    public bool pinyinEnabled;
    public JudgeDifficulty difficulty = JudgeDifficulty.Normal;
}

public sealed class ForwardStrikeSessionContext : MonoBehaviour
{
    private static ForwardStrikeSessionContext instance;

    [SerializeField] private ForwardStrikeSessionConfig currentSession = new ForwardStrikeSessionConfig();

    public static ForwardStrikeSessionContext Instance => instance;
    public ForwardStrikeSessionConfig CurrentSession => currentSession;
    public bool HasActiveSession => currentSession != null && currentSession.articleIds != null && currentSession.articleIds.Count > 0;
    public event Action SessionChanged;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Bootstrap()
    {
        if (instance != null) return;
        GameObject services = new GameObject("ForwardStrikeSessionServices");
        services.AddComponent<ForwardStrikeSessionContext>();
        services.AddComponent<ForwardStrikeUserProfileStore>();
    }

    private void Awake()
    {
        if (instance != null && instance != this)
        {
            Destroy(gameObject);
            return;
        }
        instance = this;
        DontDestroyOnLoad(gameObject);
        if (currentSession == null) currentSession = new ForwardStrikeSessionConfig();
    }

    public void BeginSession(ForwardStrikeSessionConfig config)
    {
        currentSession = Clone(config);
        SessionChanged?.Invoke();
    }

    public void SetCurrentArticleIndex(int index)
    {
        if (currentSession == null) currentSession = new ForwardStrikeSessionConfig();
        currentSession.currentArticleIndex = Mathf.Max(0, index);
        SessionChanged?.Invoke();
    }

    public void ClearSession()
    {
        currentSession = new ForwardStrikeSessionConfig();
        SessionChanged?.Invoke();
    }

    private static ForwardStrikeSessionConfig Clone(ForwardStrikeSessionConfig source)
    {
        if (source == null) return new ForwardStrikeSessionConfig();
        ForwardStrikeSessionConfig copy = new ForwardStrikeSessionConfig();
        copy.userId = source.userId ?? string.Empty;
        copy.collectionId = source.collectionId ?? string.Empty;
        copy.articleIds = source.articleIds == null ? new List<string>() : new List<string>(source.articleIds);
        copy.selectedArticles = new List<ForwardStrikeSelectedArticleEntry>();
        if (source.selectedArticles != null)
        {
            for (int i = 0; i < source.selectedArticles.Count; i++)
            {
                ForwardStrikeSelectedArticleEntry entry = source.selectedArticles[i];
                if (entry == null) continue;
                copy.selectedArticles.Add(new ForwardStrikeSelectedArticleEntry
                {
                    entryId = entry.entryId ?? string.Empty,
                    articleId = entry.articleId ?? string.Empty,
                    practiceCount = Mathf.Clamp(entry.practiceCount <= 0 ? 8 : entry.practiceCount, 1, 24),
                    sourceType = entry.sourceType ?? string.Empty,
                    sourceCollectionId = entry.sourceCollectionId ?? string.Empty,
                    sourceCollectionTitle = entry.sourceCollectionTitle ?? string.Empty
                });
            }
        }
        copy.currentArticleIndex = Mathf.Max(0, source.currentArticleIndex);
        copy.backgroundId = source.backgroundId ?? string.Empty;
        copy.fighterId = source.fighterId ?? string.Empty;
        copy.narrationEnabled = source.narrationEnabled;
        copy.attackSoundEnabled = source.attackSoundEnabled;
        copy.pinyinEnabled = source.pinyinEnabled;
        copy.difficulty = source.difficulty;
        return copy;
    }

    private void OnDestroy()
    {
        if (instance == this) instance = null;
    }
}
