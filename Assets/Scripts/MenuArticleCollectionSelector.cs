using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using UnityEngine.Networking;

/// <summary>
/// Menu 页文章选择器：展示区和搜索结果均通过鼠标左键追加到已选择区域，只有“开始练习”才进入 PlayScene。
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
    [SerializeField] private MenuArticleSearchCard articleSearchCardPrefab;
    [SerializeField] private GameObject emptySearchState;
    [SerializeField] private GameObject searchLoadingState;

    [Header("搜索")]
    [SerializeField] private TMP_InputField searchInput;
    [SerializeField] private Button searchArticleButton;
    [SerializeField] private Button searchCollectionButton;
    [SerializeField] private Button clearSearchButton;
    [SerializeField] private TMP_Text modeLabel;

    [Header("已选择区域")]
    [SerializeField] private Transform selectedArticlesContent;
    [SerializeField] private MenuSelectedArticleItem selectedArticlePrefab;
    [SerializeField] private Button clearSelectedButton;
    [SerializeField] private Button startPracticeButton;

    [Header("诊断日志")]
    [SerializeField] private bool verboseLogging = true;

    private readonly List<GameObject> spawnedCards = new List<GameObject>();
    private readonly List<GameObject> spawnedSelectedArticles = new List<GameObject>();
    private readonly List<string> selectedArticleIds = new List<string>();
    private bool showingSearchResults;
    private bool searchBusy;
    private bool initializationStarted;
    private ForwardStrikeRemoteCatalogDocument remoteCatalog;
    private readonly Dictionary<string, Sprite> remoteCoverSprites = new Dictionary<string, Sprite>(StringComparer.OrdinalIgnoreCase);
    private SearchMode currentSearchMode;

    private enum SearchMode
    {
        None,
        Articles,
        Collections
    }

    public bool ShowingSearchResults => showingSearchResults;
    public IReadOnlyList<string> SelectedArticleIds => selectedArticleIds;

    private void Awake()
    {
        Log("Awake 开始。articleCatalog=" + (articleCatalog == null ? "NULL" : "OK")
            + ", listArea=" + (listArea == null ? "NULL" : "OK")
            + ", cardPrefab=" + (cardPrefab == null ? "NULL" : "OK")
            + ", selectedArticlesContent=" + (selectedArticlesContent == null ? "NULL" : selectedArticlesContent.name)
            + ", selectedArticlePrefab=" + (selectedArticlePrefab == null ? "NULL" : selectedArticlePrefab.name));
        if (searchArticleButton != null) searchArticleButton.onClick.AddListener(SearchSingleArticles);
        if (searchCollectionButton != null) searchCollectionButton.onClick.AddListener(SearchArticleCollections);
        if (clearSearchButton != null) clearSearchButton.onClick.AddListener(ClearSearchAndShowDisplay);
        if (clearSelectedButton != null) clearSelectedButton.onClick.AddListener(ClearSelectedArticles);
        if (startPracticeButton != null) startPracticeButton.onClick.AddListener(StartPractice);
        Log("按钮监听绑定完成。searchArticle=" + (searchArticleButton == null ? "NULL" : "OK")
            + ", searchCollection=" + (searchCollectionButton == null ? "NULL" : "OK")
            + ", clearSelected=" + (clearSelectedButton == null ? "NULL" : "OK")
            + ", startPractice=" + (startPracticeButton == null ? "NULL" : "OK"));
        Log("等待认证通过后初始化文章选择器。");
    }

    public void InitializeAfterAuthentication()
    {
        if (initializationStarted)
        {
            Log("文章选择器已经初始化，忽略重复调用。");
            return;
        }

        initializationStarted = true;
        RestoreLastSelectedArticles();
        Log("认证通过，恢复上次选择完成，文章数量=" + selectedArticleIds.Count);
        ShowDisplayArea();
        RefreshSelectedArticlesView();
        StartCoroutine(LoadRemoteCatalog());
    }

    private void Log(string message)
    {
        if (verboseLogging) Debug.Log("[MenuSelector] " + message, this);
    }

    private void LogWarning(string message)
    {
        Debug.LogWarning("[MenuSelector] " + message, this);
    }

    private void LogError(string message)
    {
        Debug.LogError("[MenuSelector] " + message, this);
    }

    private IEnumerator LoadRemoteCatalog()
    {
        ForwardStrikeRemoteCatalogService service = FindFirstObjectByType<ForwardStrikeRemoteCatalogService>();
        if (service == null) service = new GameObject("ForwardStrikeRemoteCatalogService").AddComponent<ForwardStrikeRemoteCatalogService>();
        Log("开始加载 Menu 首页集合数据。service=" + service.name + ", mode=" + service.SourceMode);
        string error = string.Empty;
        yield return service.LoadMenuCollections((value, message) => { remoteCatalog = value; error = message; });
        if (remoteCatalog == null)
        {
            LogWarning("Menu 首页集合数据加载失败：" + error);
            yield break;
        }
        Log("Menu 首页集合数据加载成功。articles=" + (remoteCatalog.articles == null ? 0 : remoteCatalog.articles.Length)
            + ", collections=" + (remoteCatalog.collections == null ? 0 : remoteCatalog.collections.Length));
        yield return LoadCollectionDetails(service);
        Log("集合详情加载流程完成，开始刷新展示区");
        RenderDisplayCollections();
        RefreshSelectedArticlesView();
    }

    private IEnumerator LoadCollectionDetails(ForwardStrikeRemoteCatalogService service)
    {
        if (service == null || remoteCatalog == null || remoteCatalog.collections == null) yield break;
        for (int i = 0; i < remoteCatalog.collections.Length; i++)
        {
            ForwardStrikeRemoteCollectionMetadata indexedCollection = remoteCatalog.collections[i];
            if (indexedCollection == null)
            {
                LogWarning("集合索引第 " + i + " 项为空，跳过");
                continue;
            }
            if (string.IsNullOrWhiteSpace(indexedCollection.collectionUrl))
            {
                LogWarning("集合详情地址为空，collectionId=" + indexedCollection.collectionId);
                continue;
            }
            Log("开始加载集合详情。id=" + indexedCollection.collectionId + ", url=" + indexedCollection.collectionUrl);
            ForwardStrikeRemoteCollectionMetadata detail = null;
            string error = string.Empty;
            yield return service.LoadCollection(indexedCollection.collectionUrl, (value, message) => { detail = value; error = message; });
            if (detail != null)
            {
                if (string.IsNullOrWhiteSpace(detail.collectionId)) detail.collectionId = indexedCollection.collectionId;
                if (string.IsNullOrWhiteSpace(detail.title)) detail.title = indexedCollection.title;
                if (string.IsNullOrWhiteSpace(detail.coverImageUrl)) detail.coverImageUrl = indexedCollection.coverImageUrl;
                if (detail.contentVersion <= 0) detail.contentVersion = indexedCollection.contentVersion;
                remoteCatalog.collections[i] = detail;
                Log("集合详情加载成功。id=" + detail.collectionId + ", articleCount=" + (detail.articleIds == null ? 0 : detail.articleIds.Length)
                    + ", articleIds=" + (detail.articleIds == null ? "" : string.Join(",", detail.articleIds)));
            }
            else if (!string.IsNullOrWhiteSpace(error))
            {
                LogWarning(error + "，回退使用目录索引：" + indexedCollection.collectionId);
            }
            yield return LoadCoverSprite(indexedCollection, service);
        }
    }

    private IEnumerator LoadCoverSprite(ForwardStrikeRemoteCollectionMetadata collection, ForwardStrikeRemoteCatalogService service)
    {
        if (collection == null || string.IsNullOrWhiteSpace(collection.coverImageUrl)) yield break;
        string url = collection.coverImageUrl;
        if (!url.Contains("://"))
        {
            url = System.IO.Path.Combine(Application.streamingAssetsPath, url).Replace("\\", "/");
            if (!url.StartsWith("file://", StringComparison.OrdinalIgnoreCase)) url = "file://" + url;
        }
        using (UnityWebRequest request = UnityWebRequestTexture.GetTexture(url))
        {
            yield return request.SendWebRequest();
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("读取集合封面失败：" + collection.collectionId + "，" + request.error, this);
                yield break;
            }
            Texture2D texture = DownloadHandlerTexture.GetContent(request);
            if (texture != null) remoteCoverSprites[collection.collectionId] = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), new Vector2(0.5f, 0.5f));
        }
    }

    public void SearchSingleArticles()
    {
        SubmitSearch(SearchMode.Articles);
    }

    public void SearchArticleCollections()
    {
        SubmitSearch(SearchMode.Collections);
    }

    private void SubmitSearch(SearchMode mode)
    {
        if (searchBusy)
        {
            Log("搜索正在进行，忽略重复请求");
            return;
        }
        string query = searchInput == null ? string.Empty : searchInput.text.Trim();
        Log("提交搜索。mode=" + mode + ", query=" + (string.IsNullOrWhiteSpace(query) ? "<空>" : query));
        if (string.IsNullOrWhiteSpace(query))
        {
            ShowDisplayArea();
            return;
        }

        currentSearchMode = mode;
        searchBusy = true;
        SetSearchLoading(true);
        StartCoroutine(SubmitSearchRoutine(mode, query));
    }

    private IEnumerator SubmitSearchRoutine(SearchMode mode, string query)
    {
        ForwardStrikeRemoteCatalogService service = FindFirstObjectByType<ForwardStrikeRemoteCatalogService>();
        if (service == null) service = new GameObject("ForwardStrikeRemoteCatalogService").AddComponent<ForwardStrikeRemoteCatalogService>();

        ForwardStrikeRemoteCatalogDocument resultCatalog = null;
        string error = string.Empty;
        if (mode == SearchMode.Articles)
        {
            yield return service.SearchArticles(query, (value, message) => { resultCatalog = value; error = message; });
        }
        else
        {
            yield return service.SearchCollections(query, (value, message) => { resultCatalog = value; error = message; });
        }

        if (resultCatalog == null)
        {
            LogWarning("搜索请求失败：" + error);
            resultCatalog = new ForwardStrikeRemoteCatalogDocument();
        }

        remoteCatalog = resultCatalog;
        if (mode == SearchMode.Articles)
        {
            List<MenuArticleCollectionSearchResult> results = SearchArticles(query);
            Log("单篇文章搜索完成，结果数量=" + results.Count);
            RenderArticleSearchResults(results);
        }
        else
        {
            yield return LoadCollectionDetails(service);
            List<MenuArticleCollectionSearchResult> results = SearchCollections(query);
            Log("文章集合搜索完成，结果数量=" + results.Count);
            RenderCollectionSearchResults(results);
        }
        SetSearchLoading(false);
        searchBusy = false;
    }

    public void ClearSearchAndShowDisplay()
    {
        if (searchInput != null) searchInput.SetTextWithoutNotify(string.Empty);
        currentSearchMode = SearchMode.None;
        ShowDisplayArea();
    }

    public void ClearSelectedArticles()
    {
        Log("清空已选择文章，清空前数量=" + selectedArticleIds.Count);
        selectedArticleIds.Clear();
        RefreshSelectedArticlesView();
    }

    public void StartPractice()
    {
        Log("点击开始练习，当前已选择文章数量=" + selectedArticleIds.Count);
        if (selectedArticleIds.Count == 0)
        {
            LogWarning("请至少选择一篇文章后再开始练习");
            return;
        }
        if (ForwardStrikeSessionContext.Instance == null)
        {
            LogError("找不到 ForwardStrikeSessionContext");
            return;
        }

        string collectionId = "menu-selection-" + DateTime.UtcNow.Ticks;
        string title = "Menu 选择文章";
        ForwardStrikeSessionConfig config = new ForwardStrikeSessionConfig
        {
            userId = ForwardStrikeUserProfileStore.Instance == null ? string.Empty : ForwardStrikeUserProfileStore.Instance.CurrentProfile.userId,
            collectionId = collectionId,
            articleIds = new List<string>(selectedArticleIds),
            currentArticleIndex = 0
        };
        if (ForwardStrikeUserProfileStore.Instance != null)
        {
            ForwardStrikeUserProfileStore.Instance.SetLastArticleCollection(collectionId, title, selectedArticleIds);
        }
        Log("开始练习会话已创建。collectionId=" + collectionId + ", articleIds=" + string.Join(",", selectedArticleIds));
        ForwardStrikeSessionContext.Instance.BeginSession(config);
        if (!string.IsNullOrWhiteSpace(playSceneName)) SceneManager.LoadScene(playSceneName.Trim());
    }

    public void ShowDisplayArea()
    {
        showingSearchResults = false;
        currentSearchMode = SearchMode.None;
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
        if (articleCatalog != null && articleCatalog.CollectionAssets != null)
        {
            if (articleCatalog.CollectionAssets.Count == 0)
            {
                definitions.Add(BuildFallbackCollection());
                RenderDefinitions(definitions);
                return;
            }
            for (int i = 0; i < fixedCollectionIds.Count && i < 3; i++)
            {
                ArticleCollectionAsset entry;
                if (articleCatalog.TryGetCollection(fixedCollectionIds[i], out entry)) definitions.Add(ToDefinition(entry, MenuArticleCollectionSource.LocalFixed));
            }
            for (int i = 0; i < articleCatalog.CollectionAssets.Count; i++)
            {
                ArticleCollectionAsset entry = articleCatalog.CollectionAssets[i];
                if (entry != null && entry.showInMenu && !ContainsCollection(definitions, entry.collectionId)) definitions.Add(ToDefinition(entry, MenuArticleCollectionSource.ServerRecommended));
            }
        }
        RenderDefinitions(definitions);
    }

    private void RenderRemoteDisplayCollections()
    {
        List<MenuArticleCollectionDefinition> definitions = new List<MenuArticleCollectionDefinition>();
        ForwardStrikeRemoteCollectionMetadata featured = FindServerFeaturedCollection();
        if (featured != null) definitions.Add(ToDefinition(featured, MenuArticleCollectionSource.ServerFeatured));

        HashSet<string> displayedIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (featured != null) displayedIds.Add(featured.collectionId);
        for (int i = 0; i < fixedCollectionIds.Count && i < 3; i++)
        {
            ForwardStrikeRemoteCollectionMetadata fixedCollection = FindRemoteCollection(fixedCollectionIds[i]);
            if (fixedCollection == null || !fixedCollection.showInMenu || !displayedIds.Add(fixedCollection.collectionId)) continue;
            definitions.Add(ToDefinition(fixedCollection, MenuArticleCollectionSource.LocalFixed));
        }

        List<ForwardStrikeRemoteCollectionMetadata> recommendations = new List<ForwardStrikeRemoteCollectionMetadata>();
        if (remoteCatalog.collections != null)
        {
            for (int i = 0; i < remoteCatalog.collections.Length; i++)
            {
                ForwardStrikeRemoteCollectionMetadata collection = remoteCatalog.collections[i];
                if (collection == null || !collection.showInMenu || displayedIds.Contains(collection.collectionId) || IsServerFeatured(collection)) continue;
                if (ContainsString(fixedCollectionIds, collection.collectionId)) continue;
                recommendations.Add(collection);
            }
        }
        recommendations.Sort((a, b) => a.sortOrder.CompareTo(b.sortOrder));
        for (int i = 0; i < recommendations.Count; i++)
        {
            ForwardStrikeRemoteCollectionMetadata collection = recommendations[i];
            if (displayedIds.Add(collection.collectionId)) definitions.Add(ToDefinition(collection, MenuArticleCollectionSource.ServerRecommended));
        }
        RenderDefinitions(definitions);
    }

    private List<MenuArticleCollectionSearchResult> SearchArticles(string query)
    {
        List<MenuArticleCollectionSearchResult> results = new List<MenuArticleCollectionSearchResult>();
        if (remoteCatalog != null && remoteCatalog.articles != null)
        {
            for (int i = 0; i < remoteCatalog.articles.Length; i++)
            {
                ForwardStrikeRemoteArticleMetadata article = remoteCatalog.articles[i];
                if (article == null || !MatchesArticle(article, query)) continue;
                results.Add(new MenuArticleCollectionSearchResult
                {
                    collection = ToSingleArticleDefinition(article),
                    matchedArticleIds = new List<string> { article.articleId }
                });
            }
            return results;
        }
        if (articleCatalog == null || articleCatalog.Articles == null) return results;
        for (int i = 0; i < articleCatalog.Articles.Count; i++)
        {
            ArticleCatalogEntry article = articleCatalog.Articles[i];
            if (article == null || !MatchesArticle(article, query)) continue;
            results.Add(new MenuArticleCollectionSearchResult
            {
                collection = ToSingleArticleDefinition(article),
                matchedArticleIds = new List<string> { article.articleId }
            });
        }
        return results;
    }

    private List<MenuArticleCollectionSearchResult> SearchCollections(string query)
    {
        if (remoteCatalog != null) return SearchRemoteCollections(query);
        List<MenuArticleCollectionSearchResult> results = new List<MenuArticleCollectionSearchResult>();
        if (articleCatalog == null || articleCatalog.CollectionAssets == null) return results;
        for (int i = 0; i < articleCatalog.CollectionAssets.Count; i++)
        {
            ArticleCollectionAsset entry = articleCatalog.CollectionAssets[i];
            if (entry == null) continue;
            MenuArticleCollectionSearchResult result = BuildSearchResult(entry, query);
            if (result != null) results.Add(result);
        }
        return results;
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
            if (matched) results.Add(new MenuArticleCollectionSearchResult { collection = ToDefinition(collection, MenuArticleCollectionSource.SearchResult), matchedArticleIds = new List<string>() });
        }
        return results;
    }

    private void RenderArticleSearchResults(List<MenuArticleCollectionSearchResult> results)
    {
        showingSearchResults = true;
        if (modeLabel != null) modeLabel.text = "单篇文章搜索结果";
        ClearCards();
        if (emptySearchState != null) emptySearchState.SetActive(results == null || results.Count == 0);
        if (results != null) for (int i = 0; i < results.Count; i++) CreateArticleSearchCard(results[i]);
        Log("单篇文章搜索 Card 刷新完成，生成数量=" + (results == null ? 0 : results.Count));
        SetSearchState(false);
    }

    private void RenderCollectionSearchResults(List<MenuArticleCollectionSearchResult> results)
    {
        showingSearchResults = true;
        if (modeLabel != null) modeLabel.text = "文章集合搜索结果";
        RenderSearchResults(results);
    }

    private void RenderSearchResults(List<MenuArticleCollectionSearchResult> results)
    {
        ClearCards();
        if (emptySearchState != null) emptySearchState.SetActive(results == null || results.Count == 0);
        if (results != null) for (int i = 0; i < results.Count; i++) CreateSearchCard(results[i]);
        SetSearchState(false);
    }

    private void RenderDefinitions(List<MenuArticleCollectionDefinition> definitions)
    {
        Log("刷新展示 Card。definitionCount=" + (definitions == null ? 0 : definitions.Count));
        ClearCards();
        if (emptySearchState != null) emptySearchState.SetActive(false);
        if (definitions == null) return;
        for (int i = 0; i < definitions.Count; i++)
        {
            MenuArticleCollectionDefinition definition = definitions[i];
            Log("准备生成 Card。id=" + (definition == null ? "NULL" : definition.collectionId)
                + ", articleCount=" + (definition == null || definition.articleIds == null ? 0 : definition.articleIds.Count)
                + ", isEmpty=" + (definition == null || definition.isEmpty));
            CreateCard(definition);
        }
    }

    private void CreateCard(MenuArticleCollectionDefinition definition)
    {
        if (cardPrefab == null || listArea == null)
        {
            LogError("无法生成 Card。cardPrefab=" + (cardPrefab == null ? "NULL" : "OK") + ", listArea=" + (listArea == null ? "NULL" : "OK"));
            return;
        }
        MenuArticleCollectionCard card = Instantiate(cardPrefab, listArea);
        card.Bind(definition, AddCollectionToSelection);
        spawnedCards.Add(card.gameObject);
        Log("Card 生成完成。object=" + card.gameObject.name + ", id=" + (definition == null ? "NULL" : definition.collectionId));
    }

    private void CreateSearchCard(MenuArticleCollectionSearchResult result)
    {
        if (cardPrefab == null || listArea == null)
        {
            LogError("无法生成搜索结果 Card。cardPrefab=" + (cardPrefab == null ? "NULL" : "OK") + ", listArea=" + (listArea == null ? "NULL" : "OK"));
            return;
        }
        MenuArticleCollectionCard card = Instantiate(cardPrefab, listArea);
        card.BindSearchResult(result, AddCollectionToSelection);
        spawnedCards.Add(card.gameObject);
        Log("搜索结果 Card 生成完成。object=" + card.gameObject.name);
    }

    private void CreateArticleSearchCard(MenuArticleCollectionSearchResult result)
    {
        if (articleSearchCardPrefab == null || listArea == null)
        {
            LogError("无法生成单篇文章搜索 Card。articleSearchCardPrefab=" + (articleSearchCardPrefab == null ? "NULL" : "OK") + ", listArea=" + (listArea == null ? "NULL" : "OK"));
            return;
        }
        if (result == null || result.collection == null)
        {
            LogWarning("单篇文章搜索结果为空，跳过生成 Card");
            return;
        }
        MenuArticleSearchCard card = Instantiate(articleSearchCardPrefab, listArea);
        card.Bind(result.collection, AddArticleToSelection);
        spawnedCards.Add(card.gameObject);
        Log("单篇文章搜索 Card 生成完成。object=" + card.gameObject.name + ", articleId=" + card.ArticleId);
    }

    private void AddCollectionToSelection(MenuArticleCollectionDefinition collection)
    {
        Log("收到集合点击回调。id=" + (collection == null ? "NULL" : collection.collectionId)
            + ", isEmpty=" + (collection == null || collection.isEmpty)
            + ", articleCount=" + (collection == null || collection.articleIds == null ? 0 : collection.articleIds.Count));
        if (collection == null || collection.isEmpty || collection.articleIds == null)
        {
            LogWarning("集合点击回调未添加文章：集合为空或 articleIds 为空");
            return;
        }
        for (int i = 0; i < collection.articleIds.Count; i++)
        {
            string articleId = collection.articleIds[i];
            if (string.IsNullOrWhiteSpace(articleId))
            {
                LogWarning("集合中存在空 articleId，跳过");
                continue;
            }
            if (ContainsSelectedArticle(articleId))
            {
                Log("文章已存在，跳过重复项：" + articleId);
                continue;
            }
            selectedArticleIds.Add(articleId);
            Log("添加文章：" + articleId);
        }
        Log("集合添加完成，selectedArticleIds 数量=" + selectedArticleIds.Count);
        RefreshSelectedArticlesView();
    }

    private void AddArticleToSelection(string articleId)
    {
        Log("收到单篇文章点击回调。articleId=" + articleId + ", selectedCountBefore=" + selectedArticleIds.Count);
        if (string.IsNullOrWhiteSpace(articleId))
        {
            LogWarning("单篇文章点击回调未添加文章：articleId 为空");
            return;
        }
        if (ContainsSelectedArticle(articleId))
        {
            Log("单篇文章已存在，跳过重复项：" + articleId);
            return;
        }
        selectedArticleIds.Add(articleId);
        Log("单篇文章添加完成，selectedArticleIds 数量=" + selectedArticleIds.Count);
        RefreshSelectedArticlesView();
    }

    private bool ContainsSelectedArticle(string articleId)
    {
        for (int i = 0; i < selectedArticleIds.Count; i++)
            if (string.Equals(selectedArticleIds[i], articleId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void RefreshSelectedArticlesView()
    {
        Log("刷新已选择文章区域。selectedCount=" + selectedArticleIds.Count
            + ", content=" + (selectedArticlesContent == null ? "NULL" : selectedArticlesContent.name)
            + ", prefab=" + (selectedArticlePrefab == null ? "NULL" : selectedArticlePrefab.name));
        ClearSelectedArticleItems();
        if (selectedArticlesContent == null || selectedArticlePrefab == null)
        {
            LogError("无法刷新已选择文章区域：selectedArticlesContent 或 selectedArticlePrefab 为空");
            return;
        }
        for (int i = 0; i < selectedArticleIds.Count; i++)
        {
            string id = selectedArticleIds[i];
            string title = id;
            string author = string.Empty;
            ForwardStrikeRemoteArticleMetadata remoteArticle = FindRemoteArticle(id);
            if (remoteArticle != null) { title = string.IsNullOrWhiteSpace(remoteArticle.title) ? id : remoteArticle.title; author = remoteArticle.authorName; }
            else if (articleCatalog != null && articleCatalog.TryGetArticle(id, out ArticleCatalogEntry localArticle) && localArticle != null)
            { title = string.IsNullOrWhiteSpace(localArticle.title) ? id : localArticle.title; author = localArticle.authorName; }

            MenuSelectedArticleItem item = Instantiate(selectedArticlePrefab, selectedArticlesContent);
            item.Bind(id, title, author, RemoveSelectedArticle);
            spawnedSelectedArticles.Add(item.gameObject);
            Log("已选择文章条目生成。id=" + id + ", title=" + title + ", object=" + item.gameObject.name
                + ", active=" + item.gameObject.activeSelf + ", parent=" + item.transform.parent.name);
        }
        Log("已选择文章区域刷新完成，生成数量=" + spawnedSelectedArticles.Count);
    }

    private void RemoveSelectedArticle(string articleId)
    {
        Log("请求删除已选择文章：" + articleId);
        for (int i = selectedArticleIds.Count - 1; i >= 0; i--)
        {
            if (string.Equals(selectedArticleIds[i], articleId, StringComparison.OrdinalIgnoreCase))
                selectedArticleIds.RemoveAt(i);
        }
        Log("删除完成，剩余文章数量=" + selectedArticleIds.Count);
        RefreshSelectedArticlesView();
    }

    private void ClearSelectedArticleItems()
    {
        Log("清理旧的已选择文章条目，数量=" + spawnedSelectedArticles.Count);
        for (int i = 0; i < spawnedSelectedArticles.Count; i++)
            if (spawnedSelectedArticles[i] != null) Destroy(spawnedSelectedArticles[i]);
        spawnedSelectedArticles.Clear();
    }

    private ForwardStrikeRemoteArticleMetadata FindRemoteArticle(string articleId)
    {
        if (remoteCatalog == null || remoteCatalog.articles == null) return null;
        for (int i = 0; i < remoteCatalog.articles.Length; i++) if (remoteCatalog.articles[i] != null && string.Equals(remoteCatalog.articles[i].articleId, articleId, StringComparison.Ordinal)) return remoteCatalog.articles[i];
        return null;
    }

    private ForwardStrikeRemoteCollectionMetadata FindRemoteCollection(string collectionId)
    {
        if (remoteCatalog == null || remoteCatalog.collections == null || string.IsNullOrWhiteSpace(collectionId)) return null;
        for (int i = 0; i < remoteCatalog.collections.Length; i++)
        {
            ForwardStrikeRemoteCollectionMetadata collection = remoteCatalog.collections[i];
            if (collection != null && string.Equals(collection.collectionId, collectionId, StringComparison.OrdinalIgnoreCase)) return collection;
        }
        return null;
    }

    private ForwardStrikeRemoteCollectionMetadata FindServerFeaturedCollection()
    {
        if (remoteCatalog == null || remoteCatalog.collections == null) return null;
        ForwardStrikeRemoteCollectionMetadata fallback = null;
        for (int i = 0; i < remoteCatalog.collections.Length; i++)
        {
            ForwardStrikeRemoteCollectionMetadata collection = remoteCatalog.collections[i];
            if (collection == null || !collection.showInMenu || ContainsString(fixedCollectionIds, collection.collectionId)) continue;
            if (string.Equals(collection.menuDisplayType, "serverFeatured", StringComparison.OrdinalIgnoreCase)) return collection;
            if (collection.menuSlot == 1 && fallback == null) fallback = collection;
        }
        return fallback;
    }

    private static bool IsServerFeatured(ForwardStrikeRemoteCollectionMetadata collection)
    {
        return collection != null && (string.Equals(collection.menuDisplayType, "serverFeatured", StringComparison.OrdinalIgnoreCase) || collection.menuSlot == 1);
    }

    private static bool ContainsString(List<string> values, string value)
    {
        if (values == null || string.IsNullOrWhiteSpace(value)) return false;
        for (int i = 0; i < values.Count; i++) if (string.Equals(values[i], value, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void RestoreLastSelectedArticles()
    {
        ForwardStrikeUserProfileStore store = ForwardStrikeUserProfileStore.Instance;
        if (store == null || store.CurrentProfile == null || store.CurrentProfile.lastCollectionArticleIds == null) return;
        selectedArticleIds.Clear();
        for (int i = 0; i < store.CurrentProfile.lastCollectionArticleIds.Count; i++)
        {
            string articleId = store.CurrentProfile.lastCollectionArticleIds[i];
            if (!string.IsNullOrWhiteSpace(articleId) && !ContainsSelectedArticle(articleId)) selectedArticleIds.Add(articleId);
        }
    }

    private MenuArticleCollectionDefinition ToSingleArticleDefinition(ForwardStrikeRemoteArticleMetadata article)
    {
        return new MenuArticleCollectionDefinition { collectionId = article.articleId, title = article.title, subtitle = string.IsNullOrWhiteSpace(article.authorName) ? "单篇文章" : article.authorName, description = article.dynasty, articleIds = new List<string> { article.articleId }, source = MenuArticleCollectionSource.SearchResult, isEmpty = false };
    }

    private MenuArticleCollectionDefinition ToSingleArticleDefinition(ArticleCatalogEntry article)
    {
        return new MenuArticleCollectionDefinition { collectionId = article.articleId, title = article.title, subtitle = string.IsNullOrWhiteSpace(article.authorName) ? "单篇文章" : article.authorName, description = article.dynasty, articleIds = new List<string> { article.articleId }, source = MenuArticleCollectionSource.SearchResult, isEmpty = false };
    }

    private static bool MatchesArticle(ForwardStrikeRemoteArticleMetadata article, string query) => Contains(article.articleId, query) || Contains(article.title, query) || Contains(article.authorName, query) || Contains(article.dynasty, query) || ContainsAny(article.tags, query);
    private static bool MatchesArticle(ArticleCatalogEntry article, string query) => Contains(article.articleId, query) || Contains(article.title, query) || Contains(article.authorName, query) || Contains(article.dynasty, query);

    private MenuArticleCollectionSearchResult BuildSearchResult(ArticleCollectionAsset entry, string query)
    {
        bool matched = Contains(entry.collectionId, query) || Contains(entry.title, query) || Contains(entry.description, query) || Contains(entry.category, query) || ContainsAny(entry.tags, query);
        if (!matched) return null;
        return new MenuArticleCollectionSearchResult { collection = ToDefinition(entry, MenuArticleCollectionSource.SearchResult), matchedArticleIds = new List<string>() };
    }

    private MenuArticleCollectionDefinition ToDefinition(ForwardStrikeRemoteCollectionMetadata collection, MenuArticleCollectionSource source)
    {
        string subtitle = source == MenuArticleCollectionSource.SearchResult ? "搜索结果" : source == MenuArticleCollectionSource.ServerFeatured ? "后台精选" : source == MenuArticleCollectionSource.LocalFixed ? "固定文集" : "推荐文集";
        return new MenuArticleCollectionDefinition { collectionId = collection.collectionId, title = collection.title, subtitle = subtitle, description = collection.description, coverSprite = FindRemoteCover(collection.collectionId), category = collection.category, difficulty = collection.difficulty, tags = collection.tags == null ? new List<string>() : new List<string>(collection.tags), articleIds = collection.articleIds == null ? new List<string>() : new List<string>(collection.articleIds), source = source, isEmpty = collection.articleIds == null || collection.articleIds.Length == 0 };
    }

    private Sprite FindRemoteCover(string collectionId)
    {
        if (string.IsNullOrWhiteSpace(collectionId)) return null;
        remoteCoverSprites.TryGetValue(collectionId, out Sprite sprite);
        return sprite;
    }

    private MenuArticleCollectionDefinition ToDefinition(ArticleCollectionAsset entry, MenuArticleCollectionSource source)
    {
        return new MenuArticleCollectionDefinition { collectionId = entry.collectionId, title = entry.title, subtitle = source == MenuArticleCollectionSource.ServerRecommended ? "推荐文集" : "本地文集", description = entry.description, coverSprite = entry.coverSprite, category = entry.category, difficulty = entry.difficulty, tags = entry.tags == null ? new List<string>() : new List<string>(entry.tags), articleIds = entry.articleIds == null ? new List<string>() : new List<string>(entry.articleIds), source = source, isEmpty = entry.articleIds == null || entry.articleIds.Count == 0 };
    }

    private MenuArticleCollectionDefinition BuildRecentCollection()
    {
        ForwardStrikeUserProfile profile = ForwardStrikeUserProfileStore.Instance == null ? null : ForwardStrikeUserProfileStore.Instance.CurrentProfile;
        if (profile != null && !string.IsNullOrWhiteSpace(profile.lastCollectionId) && profile.lastCollectionArticleIds != null && profile.lastCollectionArticleIds.Count > 0)
            return new MenuArticleCollectionDefinition { collectionId = profile.lastCollectionId, title = string.IsNullOrWhiteSpace(profile.lastCollectionTitle) ? "最近使用" : profile.lastCollectionTitle, subtitle = "上次使用的文章集合", category = "最近使用", articleIds = new List<string>(profile.lastCollectionArticleIds), source = MenuArticleCollectionSource.RecentUsed, isEmpty = false };
        return new MenuArticleCollectionDefinition { collectionId = "recent-used", title = "最近使用", subtitle = "完成一次练习后会显示在这里", source = MenuArticleCollectionSource.RecentUsed, isEmpty = true };
    }

    private MenuArticleCollectionDefinition BuildFallbackCollection()
    {
        ArticleCollectionAsset entry = ScriptableObject.CreateInstance<ArticleCollectionAsset>();
        entry.collectionId = "local-all-articles";
        entry.title = "全部本地文章";
        if (articleCatalog != null && articleCatalog.Articles != null) for (int i = 0; i < articleCatalog.Articles.Count; i++) if (articleCatalog.Articles[i] != null && !string.IsNullOrWhiteSpace(articleCatalog.Articles[i].articleId)) entry.articleIds.Add(articleCatalog.Articles[i].articleId);
        return ToDefinition(entry, MenuArticleCollectionSource.LocalFixed);
    }

    private static bool ContainsCollection(List<MenuArticleCollectionDefinition> definitions, string id) { for (int i = 0; i < definitions.Count; i++) if (definitions[i] != null && string.Equals(definitions[i].collectionId, id, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    private static bool Contains(string value, string query) => !string.IsNullOrWhiteSpace(value) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    private static bool ContainsAny(List<string> values, string query) { if (values == null) return false; for (int i = 0; i < values.Count; i++) if (Contains(values[i], query)) return true; return false; }
    private static bool ContainsAny(string[] values, string query) { if (values == null) return false; for (int i = 0; i < values.Length; i++) if (Contains(values[i], query)) return true; return false; }
    private void ClearCards() { for (int i = 0; i < spawnedCards.Count; i++) if (spawnedCards[i] != null) Destroy(spawnedCards[i]); spawnedCards.Clear(); }
    private void SetSearchLoading(bool loading) { if (searchLoadingState != null) searchLoadingState.SetActive(loading); if (searchArticleButton != null) searchArticleButton.interactable = !loading; if (searchCollectionButton != null) searchCollectionButton.interactable = !loading; }
    private void SetSearchState(bool loading) { if (emptySearchState != null && !showingSearchResults) emptySearchState.SetActive(false); if (searchLoadingState != null) searchLoadingState.SetActive(loading); }
}
