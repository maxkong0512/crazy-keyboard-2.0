using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 文章内容加载边界。
/// 
/// 调用方只传递 articleId；仓库先从 ArticleCatalog 确认元数据，再从已登记内容资源或 Resources 路径加载对应 ArticleData。
/// 页面不需要了解文件路径、资源类型或缓存实现。未来替换为 Addressables/下载缓存时，只需调整本类。
/// </summary>
public sealed class ArticleRepository : MonoBehaviour
{
    private static ArticleRepository _instance;

    [SerializeField]
    [Tooltip("全局文章目录表。请拖入 Assets/Data/Articles/ArticleCatalog.asset。")]
    private ArticleCatalog articleCatalog;

    [SerializeField]
    [Tooltip("第一版本地文章内容资源注册表。每个 ArticleData.ArticleId 必须与 ArticleCatalogEntry.articleId 一致。")]
    private List<ArticleData> localArticleDataAssets = new List<ArticleData>();

    private readonly Dictionary<string, ArticleData> _articleCache = new Dictionary<string, ArticleData>();
    private bool _cacheBuilt;

    /// <summary>跨场景仓库实例；若启动场景未挂载本组件则为 null。</summary>
    public static ArticleRepository Instance
    {
        get { return _instance; }
    }

    /// <summary>供主菜单和显示页面读取的文章目录资产。</summary>
    public ArticleCatalog Catalog
    {
        get { return articleCatalog; }
    }

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        RebuildLocalCache();
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    /// <summary>
    /// 按文章 ID 获取完整内容。优先使用 Inspector 登记的本地 ArticleData；若未登记则尝试 Resources.Load。
    /// 文章目录不存在、内容不存在或内容 ID 不匹配时返回 false，而不会返回错误文章。
    /// </summary>
    public bool TryLoadArticle(string articleId, out ArticleData articleData)
    {
        articleData = null;
        ArticleCatalogEntry entry;
        if (articleCatalog == null || !articleCatalog.TryGetArticle(articleId, out entry))
        {
            Debug.LogWarning("ArticleRepository 未在 ArticleCatalog 中找到文章 ID：'" + (articleId ?? string.Empty) + "'。");
            return false;
        }

        string normalizedArticleId = entry.articleId.Trim();
        if (!_cacheBuilt)
        {
            RebuildLocalCache();
        }

        articleData = entry.localArticleData;
        if (articleData == null && !_articleCache.TryGetValue(normalizedArticleId, out articleData))
        {
            articleData = LoadFromResources(entry.contentAddress);
        }

        if (articleData == null)
        {
            Debug.LogWarning(
                "ArticleRepository 未加载到文章内容：'" + normalizedArticleId +
                "'。请检查 ArticleCatalogEntry.localArticleData，或配置 contentAddress 以使用 Resources/未来远程缓存。");
            return false;
        }

        if (!string.Equals(articleData.ArticleId, normalizedArticleId, StringComparison.Ordinal))
        {
            Debug.LogWarning(
                "ArticleRepository 检测到文章 ID 不一致：目录为 '" + normalizedArticleId +
                "'，内容资源为 '" + (articleData.ArticleId ?? string.Empty) + "'。已拒绝加载以避免显示错误正文。");
            articleData = null;
            return false;
        }

        if (HasConflictingAuthorMetadata(entry.authorId, articleData.AuthorId) ||
            HasConflictingAuthorMetadata(entry.authorName, articleData.AuthorName))
        {
            Debug.LogWarning(
                "ArticleRepository 检测到作者信息不一致：文章 '" + normalizedArticleId +
                "' 的目录 authorId/authorName 为 '" + (entry.authorId ?? string.Empty) + "' / '" +
                (entry.authorName ?? string.Empty) + "'，内容资源为 '" + (articleData.AuthorId ?? string.Empty) +
                "' / '" + (articleData.AuthorName ?? string.Empty) + "'。已拒绝加载以避免错误作者背景与元数据。");
            articleData = null;
            return false;
        }

        _articleCache[normalizedArticleId] = articleData;
        return true;
    }

    /// <summary>按文章 ID 获取目录元数据，不加载正文内容。</summary>
    public bool TryGetArticleEntry(string articleId, out ArticleCatalogEntry entry)
    {
        entry = null;
        return articleCatalog != null && articleCatalog.TryGetArticle(articleId, out entry);
    }

    /// <summary>
    /// 刷新兼容性本地 ArticleData 注册表缓存。正常情况下正文引用由 ArticleCatalogEntry.localArticleData 管理；不会加载正文以外的任何资源。
    /// </summary>
    public void RebuildLocalCache()
    {
        _articleCache.Clear();
        for (int i = 0; i < localArticleDataAssets.Count; i++)
        {
            ArticleData data = localArticleDataAssets[i];
            if (data == null || string.IsNullOrWhiteSpace(data.ArticleId))
            {
                continue;
            }

            string normalizedArticleId = data.ArticleId.Trim();
            if (_articleCache.ContainsKey(normalizedArticleId))
            {
                Debug.LogWarning("ArticleRepository 的 localArticleDataAssets 中存在重复文章 ID：'" + normalizedArticleId + "'。后续重复项已忽略。");
                continue;
            }

            _articleCache.Add(normalizedArticleId, data);
        }

        _cacheBuilt = true;
    }

    /// <summary>
    /// 仅当目录与内容两侧都已填写对应字段且值不同，才视为冲突。
    /// 这样旧内容可逐步补齐 authorId / authorName，而不阻断尚未迁移的文章读取。
    /// </summary>
    private static bool HasConflictingAuthorMetadata(string catalogValue, string contentValue)
    {
        if (string.IsNullOrWhiteSpace(catalogValue) || string.IsNullOrWhiteSpace(contentValue))
        {
            return false;
        }

        return !string.Equals(catalogValue.Trim(), contentValue.Trim(), StringComparison.Ordinal);
    }

    private static ArticleData LoadFromResources(string contentAddress)
    {
        if (string.IsNullOrWhiteSpace(contentAddress))
        {
            return null;
        }

        return Resources.Load<ArticleData>(contentAddress.Trim());
    }
}
