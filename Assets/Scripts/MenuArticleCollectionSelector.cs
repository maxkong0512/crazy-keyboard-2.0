using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Menu 页文章集合选择器。
/// 搜索框输入不会改变列表，只有点击搜索按钮后才切换 List Area 内容。
/// </summary>
public sealed class MenuArticleCollectionSelector : MonoBehaviour
{
    [Header("数据")]
    [SerializeField] private ArticleCatalog articleCatalog;
    [SerializeField] private string playSceneName = "PlayScene";
    [SerializeField] private List<string> fixedCollectionIds = new List<string>();
    [SerializeField] private int recommendedCollectionStartIndex = 3;

    [Header("List Area")]
    [SerializeField] private Transform listArea;
    [SerializeField] private MenuArticleCollectionCard cardPrefab;
    [SerializeField] private GameObject emptySearchState;
    [SerializeField] private GameObject searchLoadingState;

    [Header("搜索")]
    [SerializeField] private TMP_InputField searchInput;
    [SerializeField] private Button searchButton;
    [SerializeField] private Button clearSearchButton;
    [SerializeField] private TMP_Text modeLabel;

    private readonly List<GameObject> spawnedCards = new List<GameObject>();
    private bool showingSearchResults;
    private bool searchBusy;
    private ForwardStrikeRemoteCatalogDocument remoteCatalog;

    public bool ShowingSearchResults => showingSearchResults;

    private void Awake()
    {
        if (searchButton != null) searchButton.onClick.AddListener(SubmitSearch);
        if (clearSearchButton != null) clearSearchButton.onClick.AddListener(ClearSearchAndShowDisplay);
        ShowDisplayArea();
        StartCoroutine(LoadRemoteCatalog());
    }

    private IEnumerator LoadRemoteCatalog()
    {
        ForwardStrikeRemoteCatalogService service = FindFirstObjectByType<ForwardStrikeRemoteCatalogService>();
        if (service == null) service = new GameObject("ForwardStrikeRemoteCatalogService").AddComponent<ForwardStrikeRemoteCatalogService>();
        string error = string.Empty;
        yield return service.LoadCatalog((value, message) => { remoteCatalog = value; error = message; });
        if (remoteCatalog == null)
        {
            Debug.LogWarning(error, this);
            yield break;
        }
        RenderDisplayCollections();
    }

    public void SubmitSearch()
    {
        if (searchBusy) return;
        string query = searchInput == null ? string.Empty : searchInput.text.Trim();
        if (string.IsNullOrWhiteSpace(query))
        {
            ShowDisplayArea();
            return;
        }

        searchBusy = true;
        SetSearchLoading(true);
        List<MenuArticleCollectionSearchResult> results = SearchCollections(query);
        RenderSearchResults(results);
        SetSearchLoading(false);
        searchBusy = false;
    }

    public void ClearSearchAndShowDisplay()
    {
        if (searchInput != null) searchInput.SetTextWithoutNotify(string.Empty);
        ShowDisplayArea();
    }

    public void ShowDisplayArea()
    {
        showingSearchResults = false;
        if (modeLabel != null) modeLabel.text = "推荐文集";
        RenderDisplayCollections();
        SetSearchState(false);
    }

    private void RenderDisplayCollections()
    {
        if (remoteCatalog != null)
        {
            RenderRemoteDisplayCollections();
            return;
        }
        List<MenuArticleCollectionDefinition> definitions = new List<MenuArticleCollectionDefinition>();
        definitions.Add(BuildRecentCollection());

        if (articleCatalog != null && articleCatalog.CollectionAssets != null)
        {
            if (articleCatalog.CollectionAssets.Count == 0)
            {
                definitions.Add(BuildFallbackCollection());
                RenderDefinitions(definitions);
                return;
            }

            for (int i = 0; i < fixedCollectionIds.Count && definitions.Count < 4; i++)
            {
                ArticleCollectionAsset entry;
                if (articleCatalog.TryGetCollection(fixedCollectionIds[i], out entry))
                    definitions.Add(ToDefinition(entry, MenuArticleCollectionSource.LocalFixed));
            }

            for (int i = 0; i < articleCatalog.CollectionAssets.Count; i++)
            {
                ArticleCollectionAsset entry = articleCatalog.CollectionAssets[i];
                if (entry != null && entry.showInMenu && !ContainsCollection(definitions, entry.collectionId))
                    definitions.Add(ToDefinition(entry, MenuArticleCollectionSource.ServerRecommended));
            }
        }

        RenderDefinitions(definitions);
    }

    private List<MenuArticleCollectionSearchResult> SearchCollections(string query)
    {
        if (remoteCatalog != null) return SearchRemoteCollections(query);
        List<MenuArticleCollectionSearchResult> results = new List<MenuArticleCollectionSearchResult>();
        if (articleCatalog == null || articleCatalog.CollectionAssets == null) return results;

        if (articleCatalog.CollectionAssets.Count == 0)
        {
            MenuArticleCollectionSearchResult fallbackResult = BuildSearchResult(BuildFallbackCatalogEntry(), query);
            if (fallbackResult != null) results.Add(fallbackResult);
            return results;
        }

        for (int i = 0; i < articleCatalog.CollectionAssets.Count; i++)
        {
            ArticleCollectionAsset entry = articleCatalog.CollectionAssets[i];
            if (entry == null) continue;
            MenuArticleCollectionSearchResult result = BuildSearchResult(entry, query);
            if (result != null) results.Add(result);
        }
        return results;
    }

    private void RenderRemoteDisplayCollections()
    {
        List<MenuArticleCollectionDefinition> definitions = new List<MenuArticleCollectionDefinition>();
        definitions.Add(BuildRecentCollection());
        if (remoteCatalog.collections != null)
        {
            List<ForwardStrikeRemoteCollectionMetadata> ordered = new List<ForwardStrikeRemoteCollectionMetadata>(remoteCatalog.collections);
            ordered.Sort((a, b) => (a == null ? int.MaxValue : a.sortOrder).CompareTo(b == null ? int.MaxValue : b.sortOrder));
            for (int i = 0; i < ordered.Count; i++)
            {
                ForwardStrikeRemoteCollectionMetadata collection = ordered[i];
                if (collection != null && collection.showInMenu && !ContainsCollection(definitions, collection.collectionId))
                    definitions.Add(ToDefinition(collection, MenuArticleCollectionSource.ServerRecommended));
            }
        }
        RenderDefinitions(definitions);
    }

    private List<MenuArticleCollectionSearchResult> SearchRemoteCollections(string query)
    {
        List<MenuArticleCollectionSearchResult> results = new List<MenuArticleCollectionSearchResult>();
        if (remoteCatalog.collections == null) return results;
        for (int i = 0; i < remoteCatalog.collections.Length; i++)
        {
            ForwardStrikeRemoteCollectionMetadata collection = remoteCatalog.collections[i];
            if (collection == null) continue;
            bool matched = Contains(collection.collectionId, query) || Contains(collection.title, query) || Contains(collection.description, query) || Contains(collection.category, query) || ContainsAny(collection.tags, query);
            List<string> titles = new List<string>();
            if (collection.articleIds != null)
            {
                for (int a = 0; a < collection.articleIds.Length; a++)
                {
                    ForwardStrikeRemoteArticleMetadata article = FindRemoteArticle(collection.articleIds[a]);
                    if (article != null && (Contains(article.articleId, query) || Contains(article.title, query) || Contains(article.authorName, query) || Contains(article.dynasty, query)))
                    {
                        matched = true;
                        titles.Add(string.IsNullOrWhiteSpace(article.title) ? article.articleId : article.title);
                    }
                }
            }
            if (matched) results.Add(new MenuArticleCollectionSearchResult { collection = ToDefinition(collection, MenuArticleCollectionSource.SearchResult), matchedArticleIds = titles });
        }
        return results;
    }

    private ForwardStrikeRemoteArticleMetadata FindRemoteArticle(string articleId)
    {
        if (remoteCatalog == null || remoteCatalog.articles == null) return null;
        for (int i = 0; i < remoteCatalog.articles.Length; i++)
            if (remoteCatalog.articles[i] != null && string.Equals(remoteCatalog.articles[i].articleId, articleId, StringComparison.Ordinal)) return remoteCatalog.articles[i];
        return null;
    }

    private MenuArticleCollectionDefinition ToDefinition(ForwardStrikeRemoteCollectionMetadata collection, MenuArticleCollectionSource source)
    {
        return new MenuArticleCollectionDefinition
        {
            collectionId = collection.collectionId,
            title = collection.title,
            subtitle = source == MenuArticleCollectionSource.SearchResult ? "搜索结果" : "远程目录",
            description = collection.description,
            category = collection.category,
            difficulty = collection.difficulty,
            tags = collection.tags == null ? new List<string>() : new List<string>(collection.tags),
            articleIds = collection.articleIds == null ? new List<string>() : new List<string>(collection.articleIds),
            source = source,
            isEmpty = collection.articleIds == null || collection.articleIds.Length == 0
        };
    }

    private MenuArticleCollectionSearchResult BuildSearchResult(ArticleCollectionAsset entry, string query)
    {
        bool collectionMatched = Contains(entry.collectionId, query) || Contains(entry.title, query) ||
            Contains(entry.description, query) || Contains(entry.category, query) || ContainsAny(entry.tags, query);
        List<string> matchedArticleTitles = new List<string>();
        List<string> matchedArticleIds = new List<string>();
        if (entry.articleIds != null)
        {
            for (int i = 0; i < entry.articleIds.Count; i++)
            {
                ArticleCatalogEntry article;
                if (!articleCatalog.TryGetArticle(entry.articleIds[i], out article) || article == null) continue;
                if (Contains(article.articleId, query) || Contains(article.title, query) || Contains(article.authorName, query) || Contains(article.dynasty, query))
                {
                    matchedArticleIds.Add(article.articleId);
                    matchedArticleTitles.Add(string.IsNullOrWhiteSpace(article.title) ? article.articleId : article.title);
                }
            }
        }
        if (!collectionMatched && matchedArticleIds.Count == 0) return null;

        return new MenuArticleCollectionSearchResult
        {
            collection = ToDefinition(entry, MenuArticleCollectionSource.SearchResult),
            matchedArticleIds = matchedArticleTitles
        };
    }

    private void RenderSearchResults(List<MenuArticleCollectionSearchResult> results)
    {
        showingSearchResults = true;
        if (modeLabel != null) modeLabel.text = "搜索结果";
        ClearCards();
        if (emptySearchState != null) emptySearchState.SetActive(results == null || results.Count == 0);
        if (results != null)
        {
            for (int i = 0; i < results.Count; i++) CreateSearchCard(results[i]);
        }
        SetSearchState(false);
    }

    private void RenderDefinitions(List<MenuArticleCollectionDefinition> definitions)
    {
        ClearCards();
        if (emptySearchState != null) emptySearchState.SetActive(false);
        if (definitions == null) return;
        for (int i = 0; i < definitions.Count; i++) CreateCard(definitions[i]);
    }

    private void CreateCard(MenuArticleCollectionDefinition definition)
    {
        if (cardPrefab == null || listArea == null) return;
        MenuArticleCollectionCard card = Instantiate(cardPrefab, listArea);
        card.Bind(definition, EnterCollection);
        spawnedCards.Add(card.gameObject);
    }

    private void CreateSearchCard(MenuArticleCollectionSearchResult result)
    {
        if (cardPrefab == null || listArea == null) return;
        MenuArticleCollectionCard card = Instantiate(cardPrefab, listArea);
        card.BindSearchResult(result, EnterCollection);
        spawnedCards.Add(card.gameObject);
    }

    private void EnterCollection(MenuArticleCollectionDefinition collection)
    {
        if (collection == null || collection.isEmpty || collection.articleIds == null || collection.articleIds.Count == 0) return;
        if (ForwardStrikeSessionContext.Instance == null) return;

        ForwardStrikeSessionConfig config = new ForwardStrikeSessionConfig
        {
            userId = ForwardStrikeUserProfileStore.Instance == null ? string.Empty : ForwardStrikeUserProfileStore.Instance.CurrentProfile.userId,
            collectionId = collection.collectionId,
            articleIds = new List<string>(collection.articleIds),
            currentArticleIndex = 0,
            playMode = ForwardStrikeArticlePlayMode.PlaylistLoop
        };
        if (ForwardStrikeUserProfileStore.Instance != null)
        {
            ForwardStrikeUserProfileStore.Instance.SetLastArticleCollection(
                collection.collectionId,
                collection.title,
                collection.articleIds);
        }
        ForwardStrikeSessionContext.Instance.BeginSession(config);
        if (!string.IsNullOrWhiteSpace(playSceneName)) SceneManager.LoadScene(playSceneName.Trim());
    }

    private MenuArticleCollectionDefinition BuildRecentCollection()
    {
        ForwardStrikeUserProfile profile = ForwardStrikeUserProfileStore.Instance == null
            ? null : ForwardStrikeUserProfileStore.Instance.CurrentProfile;
        if (profile != null && !string.IsNullOrWhiteSpace(profile.lastCollectionId) &&
            profile.lastCollectionArticleIds != null && profile.lastCollectionArticleIds.Count > 0)
        {
            return new MenuArticleCollectionDefinition
            {
                collectionId = profile.lastCollectionId,
                title = string.IsNullOrWhiteSpace(profile.lastCollectionTitle) ? "最近使用" : profile.lastCollectionTitle,
                subtitle = "上次使用的文章集合",
                category = "最近使用",
                articleIds = new List<string>(profile.lastCollectionArticleIds),
                source = MenuArticleCollectionSource.RecentUsed,
                isEmpty = false
            };
        }

        return new MenuArticleCollectionDefinition
        {
            collectionId = "recent-used",
            title = "最近使用",
            subtitle = "完成一次练习后会显示在这里",
            source = MenuArticleCollectionSource.RecentUsed,
            isEmpty = true
        };
    }

    private MenuArticleCollectionDefinition BuildFallbackCollection()
    {
        return ToDefinition(BuildFallbackCatalogEntry(), MenuArticleCollectionSource.LocalFixed);
    }

    private ArticleCollectionAsset BuildFallbackCatalogEntry()
    {
        ArticleCollectionAsset entry = ScriptableObject.CreateInstance<ArticleCollectionAsset>();
        entry.collectionId = "local-all-articles";
        entry.title = "全部本地文章";
        if (articleCatalog != null && articleCatalog.Articles != null)
        {
            for (int i = 0; i < articleCatalog.Articles.Count; i++)
            {
                ArticleCatalogEntry article = articleCatalog.Articles[i];
                if (article != null && !string.IsNullOrWhiteSpace(article.articleId))
                    entry.articleIds.Add(article.articleId);
            }
        }
        return entry;
    }

    private MenuArticleCollectionDefinition ToDefinition(ArticleCollectionAsset entry, MenuArticleCollectionSource source)
    {
        return new MenuArticleCollectionDefinition
        {
            collectionId = entry.collectionId,
            title = entry.title,
            subtitle = source == MenuArticleCollectionSource.ServerRecommended ? "推荐文集" : "本地文集",
            description = entry.description,
            coverSprite = entry.coverSprite,
            category = entry.category,
            difficulty = entry.difficulty,
            tags = entry.tags == null ? new List<string>() : new List<string>(entry.tags),
            articleIds = entry.articleIds == null ? new List<string>() : new List<string>(entry.articleIds),
            source = source,
            isEmpty = entry.articleIds == null || entry.articleIds.Count == 0
        };
    }

    private static bool ContainsCollection(List<MenuArticleCollectionDefinition> definitions, string id)
    {
        for (int i = 0; i < definitions.Count; i++)
            if (definitions[i] != null && string.Equals(definitions[i].collectionId, id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static bool Contains(string value, string query)
    {
        return !string.IsNullOrWhiteSpace(value) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static bool ContainsAny(List<string> values, string query)
    {
        if (values == null) return false;
        for (int i = 0; i < values.Count; i++)
            if (Contains(values[i], query)) return true;
        return false;
    }

    private static bool ContainsAny(string[] values, string query)
    {
        if (values == null) return false;
        for (int i = 0; i < values.Length; i++)
            if (Contains(values[i], query)) return true;
        return false;
    }

    private void ClearCards()
    {
        for (int i = 0; i < spawnedCards.Count; i++)
            if (spawnedCards[i] != null) Destroy(spawnedCards[i]);
        spawnedCards.Clear();
    }

    private void SetSearchLoading(bool loading)
    {
        if (searchLoadingState != null) searchLoadingState.SetActive(loading);
        if (searchButton != null) searchButton.interactable = !loading;
    }

    private void SetSearchState(bool loading)
    {
        if (emptySearchState != null && !showingSearchResults) emptySearchState.SetActive(false);
        if (searchLoadingState != null) searchLoadingState.SetActive(loading);
    }
}
