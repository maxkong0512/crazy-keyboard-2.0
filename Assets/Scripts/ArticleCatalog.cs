using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 单篇文章的轻量目录信息。
/// 正文、逐字拼音、标点和句子边界不存放在此处，而应存入 contentAddress 指向的独立文章内容资源。
/// </summary>
[Serializable]
public sealed class ArticleCatalogEntry
{
    [Tooltip("稳定且唯一的文章标识，例如 guwen_yue_xia_du_zhuo_001。不可使用列表下标代替。")]
    public string articleId;

    [Tooltip("文章内容格式版本。正文或拼音发生结构性调整时递增，用于存档兼容。")]
    public int contentVersion = 1;

    [Tooltip("文章标题。")]
    public string title;

    [Tooltip("作者唯一主键，例如 \"100001\" 或 UUID。用于作者背景等跨文章映射；不可使用 authorName 代替。")]
    public string authorId;

    [Tooltip("作者展示名称，例如李白。与 ArticleData.authorName 保持一致，用于列表显示和搜索。")]
    public string authorName;

    [Tooltip("朝代，例如唐。")]
    public string dynasty;

    [Tooltip("内容来源或校勘说明。")]
    public string source;

    [Tooltip("受控分类标签，例如唐诗、山水、五言绝句。")]
    public List<string> tags = new List<string>();

    [Range(1, 5)]
    [Tooltip("文章内容难度，仅表示字词生僻度、篇幅等；与 JudgeEngine 的容错难度无关。")]
    public int contentDifficulty = 1;

    [Tooltip("文章列表或详情页使用的可选封面。")]
    public Sprite coverSprite;

    [Min(0)]
    [Tooltip("可打汉字预估数量，供列表展示和时长估算；不作为判定依据。")]
    public int estimatedCharacterCount;

    [Min(0)]
    [Tooltip("预计练习秒数，供列表展示；不作为判定依据。")]
    public int estimatedDurationSeconds;

    [Tooltip("本地 ArticleData 内容资源。由 JSON 导入器自动维护；正式联网版本可为空，由 contentAddress 或下载缓存提供正文。")]
    public ArticleData localArticleData;

    [Tooltip("独立文章内容资源的远程地址、Resources 路径或 Addressables 键。正式联网版本可用于下载文章 JSON。")]
    public string contentAddress;
}

/// <summary>
/// 旧版嵌入式文集记录。仅用于兼容旧数据，新集合应使用 ArticleCollectionAsset。
/// </summary>
[Serializable]
[System.Obsolete("请使用 ArticleCollectionAsset；该类型仅保留旧数据兼容。")]
public sealed class ArticleCollectionCatalogEntry
{
    [Tooltip("文集唯一 ID，必须与 GameSession2.collectionId 一致。")]
    public string collectionId;

    [Tooltip("文集展示标题。")]
    public string title;

    [TextArea(2, 6)]
    [Tooltip("文集卡片展示的简介。")]
    public string description;

    [Tooltip("文集卡片展示的封面图片。")]
    public Sprite coverSprite;

    [Tooltip("文集分类。")]
    public string category;

    [Tooltip("文集搜索和筛选使用的标签。")]
    public List<string> tags = new List<string>();

    [Range(1, 5)]
    [Tooltip("文集整体难度，仅用于展示。")]
    public int difficulty = 1;

    [Tooltip("是否在 Menu 展示区显示。")]
    public bool showInMenu = true;

    [Tooltip("展示区排序权重，数值越小越靠前。")]
    public int sortOrder;

    [Tooltip("文集内文章 ID，顺序就是列表中的显示顺序。")]
    public List<string> articleIds = new List<string>();
}

/// <summary>
/// 全局文章目录表。
/// 
/// 主菜单使用本资产加载轻量文章列表、按 ID 查找、搜索和标签筛选；进入练习后，由文章仓库按 contentAddress 加载正文并交给预处理脚本。
/// 该资产不保存当前待打列表、不装载文章全文，也不参与 JudgeEngine 的拼音验证。
/// </summary>
[CreateAssetMenu(fileName = "ArticleCatalog", menuName = "Crazy Keyboard/Article Catalog", order = 1)]
public sealed class ArticleCatalog : ScriptableObject
{
    [SerializeField]
    [Tooltip("全部内置文章目录条目。articleId 必须唯一且不可为空。")]
    private List<ArticleCatalogEntry> articles = new List<ArticleCatalogEntry>();

    [SerializeField]
    [Tooltip("全部文章集合 Asset 的索引。每个集合的完整数据保存在独立 ArticleCollection*.asset 中。")]
    private List<ArticleCollectionAsset> collectionAssets = new List<ArticleCollectionAsset>();

    /// <summary>只读文章目录，供主菜单按需展示；不应修改此列表作为用户待打列表。</summary>
    public IReadOnlyList<ArticleCatalogEntry> Articles
    {
        get { return articles; }
    }

    /// <summary>只读文章集合 Asset 索引。</summary>
    public IReadOnlyList<ArticleCollectionAsset> CollectionAssets
    {
        get { return collectionAssets; }
    }

    /// <summary>根据文集 ID 查询独立文章集合 Asset。</summary>
    public bool TryGetCollection(string collectionId, out ArticleCollectionAsset collection)
    {
        collection = null;
        if (string.IsNullOrWhiteSpace(collectionId))
        {
            return false;
        }

        string normalizedCollectionId = collectionId.Trim();
        for (int i = 0; i < collectionAssets.Count; i++)
        {
            ArticleCollectionAsset candidate = collectionAssets[i];
            if (candidate != null &&
                string.Equals(candidate.collectionId, normalizedCollectionId, StringComparison.Ordinal))
            {
                collection = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>根据文章 ID 查询一条目录信息。ID 会去除两端空白；不存在时返回 false。</summary>
    public bool TryGetArticle(string articleId, out ArticleCatalogEntry entry)
    {
        entry = null;
        if (string.IsNullOrWhiteSpace(articleId))
        {
            return false;
        }

        string normalizedArticleId = articleId.Trim();
        for (int i = 0; i < articles.Count; i++)
        {
            ArticleCatalogEntry candidate = articles[i];
            if (candidate != null &&
                string.Equals(candidate.articleId, normalizedArticleId, StringComparison.Ordinal))
            {
                entry = candidate;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// 按单个受控标签精确筛选。大小写不敏感；传入空标签或不存在的标签会返回空列表。
    /// </summary>
    public List<ArticleCatalogEntry> FindByTag(string tag)
    {
        List<ArticleCatalogEntry> results = new List<ArticleCatalogEntry>();
        if (string.IsNullOrWhiteSpace(tag))
        {
            return results;
        }

        string normalizedTag = tag.Trim();
        for (int i = 0; i < articles.Count; i++)
        {
            ArticleCatalogEntry entry = articles[i];
            if (entry != null && HasTag(entry, normalizedTag))
            {
                results.Add(entry);
            }
        }

        return results;
    }

    /// <summary>
    /// 对文章 ID、标题、作者、朝代、来源和标签进行不区分大小写的关键词搜索。
    /// 查询为空时返回全部有效目录条目，便于主菜单的默认列表展示。
    /// </summary>
    public List<ArticleCatalogEntry> Search(string query)
    {
        List<ArticleCatalogEntry> results = new List<ArticleCatalogEntry>();
        string normalizedQuery = query == null ? string.Empty : query.Trim();
        for (int i = 0; i < articles.Count; i++)
        {
            ArticleCatalogEntry entry = articles[i];
            if (entry == null)
            {
                continue;
            }

            if (normalizedQuery.Length == 0 || MatchesQuery(entry, normalizedQuery))
            {
                results.Add(entry);
            }
        }

        return results;
    }

    private static bool HasTag(ArticleCatalogEntry entry, string tag)
    {
        if (entry.tags == null)
        {
            return false;
        }

        for (int i = 0; i < entry.tags.Count; i++)
        {
            if (string.Equals(entry.tags[i], tag, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesQuery(ArticleCatalogEntry entry, string query)
    {
        if (Contains(entry.articleId, query) ||
            Contains(entry.title, query) ||
            Contains(entry.authorName, query) ||
            Contains(entry.dynasty, query) ||
            Contains(entry.source, query))
        {
            return true;
        }

        if (entry.tags == null)
        {
            return false;
        }

        for (int i = 0; i < entry.tags.Count; i++)
        {
            if (Contains(entry.tags[i], query))
            {
                return true;
            }
        }

        return false;
    }

    private static bool Contains(string value, string query)
    {
        return !string.IsNullOrEmpty(value) &&
               value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
