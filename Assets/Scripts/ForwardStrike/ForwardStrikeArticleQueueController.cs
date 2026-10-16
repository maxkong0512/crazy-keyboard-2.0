using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[Serializable]
public sealed class ForwardStrikeArticlePlaylist
{
    public string playlistId;
    public string displayName;
    public List<SentenceFocusArticleData> articles = new List<SentenceFocusArticleData>();
}

/// <summary>
/// ForwardStrike 链路的文章播放列表。只管理文章资源、播放列表和当前索引，
/// 不参与 Judge、句子显示、Fighter 或音频判定。
/// </summary>
public sealed class ForwardStrikeArticleQueueController : MonoBehaviour
{
    [Header("文章播放列表")]
    [SerializeField] private List<ForwardStrikeArticlePlaylist> playlists = new List<ForwardStrikeArticlePlaylist>();
    [SerializeField] private int defaultPlaylistIndex;
    [SerializeField] private int defaultArticleIndex;
    [SerializeField] private bool wrapManualNavigation = true;

    [Header("ForwardStrike 依赖")]
    [SerializeField] private SentenceFocusArticleLoader articleLoader;
    [SerializeField] private ForwardStrikeRuntimeCoordinator runtimeCoordinator;

    private int currentPlaylistIndex = -1;
    private int currentArticleIndex = -1;
    private bool initialized;
    private List<ForwardStrikeArticlePlaylist> runtimePlaylists;

    private List<ForwardStrikeArticlePlaylist> ActivePlaylists
    {
        get { return runtimePlaylists != null ? runtimePlaylists : playlists; }
    }

    public event Action<SentenceFocusArticleData> ArticleSelected;
    public event Action<string> PlaylistChanged;

    public int CurrentPlaylistIndex { get { EnsureInitialized(); return currentPlaylistIndex; } }
    public int CurrentArticleIndex { get { EnsureInitialized(); return currentArticleIndex; } }
    public SentenceFocusArticleData CurrentArticle
    {
        get
        {
            EnsureInitialized();
            return GetArticle(currentPlaylistIndex, currentArticleIndex);
        }
    }
    public string CurrentPlaylistId
    {
        get
        {
            ForwardStrikeArticlePlaylist playlist = GetPlaylist(CurrentPlaylistIndex);
            return playlist == null ? string.Empty : (playlist.playlistId ?? string.Empty);
        }
    }
    public string CurrentPlaylistDisplayName
    {
        get
        {
            ForwardStrikeArticlePlaylist playlist = GetPlaylist(CurrentPlaylistIndex);
            return playlist == null ? string.Empty : (playlist.displayName ?? playlist.playlistId ?? string.Empty);
        }
    }
    public IReadOnlyList<ForwardStrikeArticlePlaylist> Playlists { get { return playlists; } }

    private void Awake()
    {
        FindMissingReferences();
    }

    private void Start()
    {
        EnsureInitialized();
    }

    public void RequestNextArticle()
    {
        EnsureInitialized();
        MoveArticle(1, wrapManualNavigation);
    }

    public void RequestPreviousArticle()
    {
        EnsureInitialized();
        MoveArticle(-1, wrapManualNavigation);
    }

    public bool LoadRuntimeArticleIds(IReadOnlyList<string> articleIds, int selectedIndex)
    {
        if (articleIds == null || articleIds.Count == 0) return false;
        List<SentenceFocusArticleData> matches = new List<SentenceFocusArticleData>();
        for (int i = 0; i < articleIds.Count; i++)
        {
            SentenceFocusArticleData article = FindConfiguredArticle(articleIds[i]);
            if (article != null) matches.Add(article);
        }
        if (matches.Count == 0) return false;

        runtimePlaylists = new List<ForwardStrikeArticlePlaylist>
        {
            new ForwardStrikeArticlePlaylist
            {
                playlistId = "session",
                displayName = "当前会话",
                articles = matches
            }
        };
        initialized = false;
        currentPlaylistIndex = 0;
        currentArticleIndex = Mathf.Clamp(selectedIndex, 0, matches.Count - 1);
        initialized = true;
        NotifyPlaylistChanged();
        return LoadCurrentArticle();
    }

    public bool LoadRuntimeArticles(IReadOnlyList<SentenceFocusArticleData> articles, int selectedIndex)
    {
        if (articles == null || articles.Count == 0) return false;
        List<SentenceFocusArticleData> matches = new List<SentenceFocusArticleData>();
        for (int i = 0; i < articles.Count; i++)
            if (articles[i] != null) matches.Add(articles[i]);
        if (matches.Count == 0) return false;
        runtimePlaylists = new List<ForwardStrikeArticlePlaylist>
        {
            new ForwardStrikeArticlePlaylist
            {
                playlistId = "session",
                displayName = "当前会话",
                articles = matches
            }
        };
        initialized = false;
        currentPlaylistIndex = 0;
        currentArticleIndex = Mathf.Clamp(selectedIndex, 0, matches.Count - 1);
        initialized = true;
        NotifyPlaylistChanged();
        return LoadCurrentArticle();
    }

    public bool SelectPlaylist(int playlistIndex)
    {
        if (ActivePlaylists == null || playlistIndex < 0 || playlistIndex >= ActivePlaylists.Count || !HasArticles(playlistIndex))
        {
            return false;
        }

        currentPlaylistIndex = playlistIndex;
        currentArticleIndex = 0;
        NotifyPlaylistChanged();
        return LoadCurrentArticle();
    }

    public bool SelectArticle(int articleIndex)
    {
        EnsureInitialized();
        if (!HasArticles(currentPlaylistIndex) || articleIndex < 0 || articleIndex >= ActivePlaylists[currentPlaylistIndex].articles.Count)
        {
            return false;
        }

        currentArticleIndex = articleIndex;
        return LoadCurrentArticle();
    }

    public bool SelectArticle(string articleId)
    {
        if (string.IsNullOrWhiteSpace(articleId) || ActivePlaylists == null)
        {
            return false;
        }

        for (int playlistIndex = 0; playlistIndex < ActivePlaylists.Count; playlistIndex++)
        {
            ForwardStrikeArticlePlaylist playlist = ActivePlaylists[playlistIndex];
            if (playlist == null || playlist.articles == null) continue;
            for (int articleIndex = 0; articleIndex < playlist.articles.Count; articleIndex++)
            {
                SentenceFocusArticleData article = playlist.articles[articleIndex];
                if (article != null && string.Equals(article.ArticleId, articleId, StringComparison.Ordinal))
                {
                    currentPlaylistIndex = playlistIndex;
                    currentArticleIndex = articleIndex;
                    NotifyPlaylistChanged();
                    return LoadCurrentArticle();
                }
            }
        }

        Debug.LogWarning("ForwardStrikeArticleQueueController：未找到文章 ID：" + articleId, this);
        return false;
    }

    public bool RestartCurrentArticle()
    {
        EnsureInitialized();
        return LoadCurrentArticle();
    }

    public bool MoveToNextArticle(bool wrap)
    {
        EnsureInitialized();
        return MoveArticle(1, wrap);
    }

    public bool MoveToRandomArticle(bool avoidImmediateRepeat)
    {
        EnsureInitialized();
        if (!HasArticles(currentPlaylistIndex)) return false;

        List<int> candidates = new List<int>();
        List<SentenceFocusArticleData> articles = ActivePlaylists[currentPlaylistIndex].articles;
        for (int i = 0; i < articles.Count; i++)
        {
            if (articles[i] != null && (!avoidImmediateRepeat || articles.Count == 1 || i != currentArticleIndex))
            {
                candidates.Add(i);
            }
        }

        if (candidates.Count == 0) return RestartCurrentArticle();
        currentArticleIndex = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        return LoadCurrentArticle();
    }

    private bool MoveArticle(int offset, bool wrap)
    {
        if (!HasArticles(currentPlaylistIndex)) return false;
        List<SentenceFocusArticleData> articles = ActivePlaylists[currentPlaylistIndex].articles;
        int targetIndex = currentArticleIndex + offset;
        if (targetIndex < 0 || targetIndex >= articles.Count)
        {
            if (!wrap) return false;
            targetIndex = (targetIndex % articles.Count + articles.Count) % articles.Count;
        }

        if (articles[targetIndex] == null) return false;
        currentArticleIndex = targetIndex;
        return LoadCurrentArticle();
    }

    private bool LoadCurrentArticle()
    {
        SentenceFocusArticleData article = CurrentArticle;
        if (article == null) return false;

        bool loaded = runtimeCoordinator != null
            ? runtimeCoordinator.LoadArticle(article)
            : articleLoader != null && articleLoader.LoadArticle(article);
        if (ArticleSelected != null) ArticleSelected(article);
        return loaded;
    }

    private SentenceFocusArticleData FindConfiguredArticle(string articleId)
    {
        if (string.IsNullOrWhiteSpace(articleId) || playlists == null) return null;
        for (int p = 0; p < playlists.Count; p++)
        {
            ForwardStrikeArticlePlaylist playlist = playlists[p];
            if (playlist == null || playlist.articles == null) continue;
            for (int a = 0; a < playlist.articles.Count; a++)
            {
                SentenceFocusArticleData article = playlist.articles[a];
                if (article != null && string.Equals(article.ArticleId, articleId, StringComparison.Ordinal)) return article;
            }
        }
        return null;
    }

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;

        FindMissingReferences();
        if (ActivePlaylists == null) playlists = new List<ForwardStrikeArticlePlaylist>();
        if (ActivePlaylists.Count == 0)
        {
            Debug.LogWarning("ForwardStrikeArticleQueueController：没有配置任何播放列表。", this);
            return;
        }

        int playlistIndex = Mathf.Clamp(defaultPlaylistIndex, 0, ActivePlaylists.Count - 1);
        SentenceFocusArticleData loadedArticle = articleLoader == null ? null : articleLoader.ArticleData;
        if (loadedArticle != null && TryFindArticle(loadedArticle.ArticleId, out int loadedPlaylist, out int loadedIndex))
        {
            playlistIndex = loadedPlaylist;
            currentArticleIndex = loadedIndex;
        }
        else
        {
            currentArticleIndex = Mathf.Clamp(defaultArticleIndex, 0, Mathf.Max(0, CountArticles(playlistIndex) - 1));
        }

        currentPlaylistIndex = playlistIndex;
        NotifyPlaylistChanged();
    }

    private bool TryFindArticle(string articleId, out int playlistIndex, out int articleIndex)
    {
        playlistIndex = -1;
        articleIndex = -1;
        if (string.IsNullOrEmpty(articleId) || ActivePlaylists == null) return false;
        for (int p = 0; p < ActivePlaylists.Count; p++)
        {
            ForwardStrikeArticlePlaylist playlist = ActivePlaylists[p];
            if (playlist == null || playlist.articles == null) continue;
            for (int a = 0; a < playlist.articles.Count; a++)
            {
                SentenceFocusArticleData article = playlist.articles[a];
                if (article != null && string.Equals(article.ArticleId, articleId, StringComparison.Ordinal))
                {
                    playlistIndex = p;
                    articleIndex = a;
                    return true;
                }
            }
        }
        return false;
    }

    private SentenceFocusArticleData GetArticle(int playlistIndex, int articleIndex)
    {
        if (!HasArticles(playlistIndex)) return null;
        List<SentenceFocusArticleData> articles = ActivePlaylists[playlistIndex].articles;
        return articleIndex >= 0 && articleIndex < articles.Count ? articles[articleIndex] : null;
    }

    private ForwardStrikeArticlePlaylist GetPlaylist(int index)
    {
        return ActivePlaylists != null && index >= 0 && index < ActivePlaylists.Count ? ActivePlaylists[index] : null;
    }

    private bool HasArticles(int index)
    {
        return GetPlaylist(index) != null && GetPlaylist(index).articles != null && GetPlaylist(index).articles.Count > 0;
    }

    private int CountArticles(int index)
    {
        return HasArticles(index) ? ActivePlaylists[index].articles.Count : 0;
    }

    private void NotifyPlaylistChanged()
    {
        if (PlaylistChanged != null) PlaylistChanged(CurrentPlaylistId);
    }

    private void FindMissingReferences()
    {
        if (articleLoader == null) articleLoader = FindFirstObjectByType<SentenceFocusArticleLoader>();
        if (runtimeCoordinator == null) runtimeCoordinator = FindFirstObjectByType<ForwardStrikeRuntimeCoordinator>();
    }
}
