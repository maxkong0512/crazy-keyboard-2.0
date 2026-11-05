#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class ForwardStrikeCollectionCreatorWindow : EditorWindow
{
    private const string CatalogAssetPath = "Assets/StreamingAssets/ForwardStrike/catalog.json";
    private const string CollectionAssetFolder = "Assets/Data/ArticleCollections";
    private const string CollectionRuntimeFolder = "Assets/StreamingAssets/ForwardStrike/collections";
    private const string CoverRuntimeFolder = "Assets/StreamingAssets/ForwardStrike/covers";

    private string collectionId = string.Empty;
    private string title = string.Empty;
    private string description = string.Empty;
    private string category = string.Empty;
    private string tagsText = string.Empty;
    private Sprite coverSprite;
    private int difficulty = 1;
    private bool showInMenu = true;
    private int sortOrder;
    private int menuTypeIndex;
    private int menuSlot;
    private int practiceCount = 8;
    private readonly string[] menuTypes = { "recommended", "fixed", "serverFeatured" };
    private Vector2 scrollPosition;
    private ForwardStrikeRemoteCatalogDocument catalog;
    private bool[] selectedArticles = new bool[0];
    private string statusMessage = string.Empty;
    private MessageType statusType = MessageType.Info;

    [MenuItem("ForwardStrike/Collections/Create Collection", priority = 20)]
    public static void Open()
    {
        ForwardStrikeCollectionCreatorWindow window = GetWindow<ForwardStrikeCollectionCreatorWindow>("Article Collection Asset");
        window.minSize = new Vector2(680f, 700f);
        window.Show();
    }

    private void OnEnable()
    {
        LoadCatalog();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("文章集合 Asset 创建器", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("先在 Unity 中创建或更新 ArticleCollection.asset，再导出集合 JSON、封面和 catalog.json 索引。ArticleCollection.asset 是集合的编辑源文件。", MessageType.Info);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("重新读取目录", GUILayout.Height(24f))) LoadCatalog();
        if (GUILayout.Button("加载选中 ID", GUILayout.Height(24f))) LoadExistingAsset();
        if (GUILayout.Button("清空表单", GUILayout.Height(24f))) ClearForm();
        EditorGUILayout.EndHorizontal();

        if (catalog == null)
        {
            EditorGUILayout.HelpBox("无法读取 catalog.json，请先导入单篇文章。", MessageType.Error);
            return;
        }

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        collectionId = EditorGUILayout.TextField(new GUIContent("集合 ID", "唯一 ID，例如 tang_classics_001"), collectionId);
        title = EditorGUILayout.TextField("集合标题", title);
        description = EditorGUILayout.TextArea(description, GUILayout.MinHeight(55f));
        coverSprite = (Sprite)EditorGUILayout.ObjectField("集合封面", coverSprite, typeof(Sprite), false);
        category = EditorGUILayout.TextField("分类", category);
        tagsText = EditorGUILayout.TextField(new GUIContent("标签", "使用逗号、顿号或分号分隔"), tagsText);
        difficulty = EditorGUILayout.IntSlider("难度", difficulty, 1, 5);
        showInMenu = EditorGUILayout.Toggle("在 Menu 展示", showInMenu);
        sortOrder = EditorGUILayout.IntField("推荐排序", sortOrder);
        menuTypeIndex = EditorGUILayout.Popup("菜单展示类型", menuTypeIndex, menuTypes);
        menuSlot = EditorGUILayout.IntField(new GUIContent("菜单槽位", "Album1 可使用 serverFeatured 或槽位 1"), menuSlot);
        practiceCount = EditorGUILayout.IntSlider(new GUIContent("每篇文章练习次数", "未设置时客户端使用 8 次"), practiceCount, 1, 24);

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("选择文章", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("文章必须已经存在于 catalog.json 的 articles 中。勾选顺序就是集合中的文章顺序。", MessageType.None);
        DrawArticleSelection();

        EditorGUILayout.Space(10f);
        GUI.backgroundColor = new Color(0.55f, 0.85f, 0.55f);
        if (GUILayout.Button("保存 ArticleCollection.asset 并导出", GUILayout.Height(34f))) SaveAssetAndExport();
        GUI.backgroundColor = Color.white;
        EditorGUILayout.EndScrollView();

        if (!string.IsNullOrWhiteSpace(statusMessage)) EditorGUILayout.HelpBox(statusMessage, statusType);
    }

    private void DrawArticleSelection()
    {
        if (catalog.articles == null || catalog.articles.Length == 0)
        {
            EditorGUILayout.HelpBox("catalog.json 中没有单篇文章，请先导入文章 JSON。", MessageType.Warning);
            return;
        }

        for (int i = 0; i < catalog.articles.Length; i++)
        {
            ForwardStrikeRemoteArticleMetadata article = catalog.articles[i];
            if (article == null) continue;
            string label = string.IsNullOrWhiteSpace(article.title) ? article.articleId : article.title;
            if (!string.IsNullOrWhiteSpace(article.authorName)) label += " - " + article.authorName;
            selectedArticles[i] = EditorGUILayout.ToggleLeft(label + "  [" + article.articleId + "]", selectedArticles[i]);
        }
    }

    private void LoadCatalog()
    {
        string path = Path.Combine(ProjectRoot(), CatalogAssetPath);
        try
        {
            catalog = File.Exists(path) ? JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(File.ReadAllText(path)) : new ForwardStrikeRemoteCatalogDocument();
            if (catalog == null) catalog = new ForwardStrikeRemoteCatalogDocument();
            if (catalog.articles == null) catalog.articles = new ForwardStrikeRemoteArticleMetadata[0];
            if (catalog.collections == null) catalog.collections = new ForwardStrikeRemoteCollectionMetadata[0];
            selectedArticles = new bool[catalog.articles.Length];
            SetStatus("已读取 " + catalog.articles.Length + " 篇文章。当前集合 Asset 数量：" + FindCollectionAssets().Count, MessageType.Info);
        }
        catch (Exception exception)
        {
            catalog = null;
            selectedArticles = new bool[0];
            SetStatus("读取 catalog.json 失败：" + exception.Message, MessageType.Error);
        }
    }

    private void SaveAssetAndExport()
    {
        string id = (collectionId ?? string.Empty).Trim();
        string collectionTitle = (title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(id)) { SetStatus("集合 ID 不能为空。", MessageType.Error); return; }
        if (string.IsNullOrWhiteSpace(collectionTitle)) { SetStatus("集合标题不能为空。", MessageType.Error); return; }
        if (catalog == null || catalog.articles == null) { SetStatus("当前没有可用文章目录。", MessageType.Error); return; }

        List<string> articleIds = GetSelectedArticleIds();
        if (articleIds.Count == 0) { SetStatus("至少选择一篇文章。", MessageType.Error); return; }
        EnsureFolders();
        string assetPath = FindAssetPathById(id);
        ArticleCollectionAsset asset;
        if (string.IsNullOrWhiteSpace(assetPath))
        {
            asset = CreateInstance<ArticleCollectionAsset>();
            assetPath = CollectionAssetFolder + "/" + SanitizeFileName(id) + ".asset";
            AssetDatabase.CreateAsset(asset, assetPath);
        }
        else
        {
            asset = AssetDatabase.LoadAssetAtPath<ArticleCollectionAsset>(assetPath);
        }

        Undo.RecordObject(asset, "Update Article Collection Asset");
        asset.collectionId = id;
        asset.title = collectionTitle;
        asset.description = description ?? string.Empty;
        asset.coverSprite = coverSprite;
        asset.category = category ?? string.Empty;
        asset.tags = new List<string>(ParseTags(tagsText));
        asset.difficulty = Mathf.Clamp(difficulty, 1, 5);
        asset.showInMenu = showInMenu;
        asset.sortOrder = sortOrder;
        asset.menuDisplayType = menuTypes[Mathf.Clamp(menuTypeIndex, 0, menuTypes.Length - 1)];
        asset.menuSlot = menuSlot;
        asset.practiceCount = Mathf.Clamp(practiceCount, 1, 24);
        asset.articleIds = articleIds;
        EditorUtility.SetDirty(asset);
        AssetDatabase.SaveAssets();

        if (ExportAllCollections()) SetStatus("已保存 Asset 并导出集合 JSON、封面和 catalog.json：" + assetPath, MessageType.Info);
    }

    private bool ExportAllCollections()
    {
        try
        {
            EnsureFolders();
            List<ArticleCollectionAsset> assets = FindCollectionAssets();
            List<ForwardStrikeRemoteCollectionMetadata> exported = new List<ForwardStrikeRemoteCollectionMetadata>();
            for (int i = 0; i < assets.Count; i++)
            {
                ArticleCollectionAsset asset = assets[i];
                if (asset == null || string.IsNullOrWhiteSpace(asset.collectionId)) continue;
                ForwardStrikeRemoteCollectionMetadata metadata = ToMetadata(asset);
                string detailPath = Path.Combine(ProjectRoot(), CollectionRuntimeFolder, SanitizeFileName(asset.collectionId) + ".json");
                File.WriteAllText(detailPath, JsonUtility.ToJson(metadata, true));
                metadata.collectionUrl = "ForwardStrike/collections/" + SanitizeFileName(asset.collectionId) + ".json";
                metadata.coverImageUrl = ExportCover(asset);
                File.WriteAllText(detailPath, JsonUtility.ToJson(metadata, true));
                exported.Add(ToCatalogIndex(metadata));
            }

            ForwardStrikeRemoteCatalogDocument output = LoadCatalogForExport();
            output.catalogVersion = Mathf.Max(2, output.catalogVersion);
            output.collections = MergeCollections(output.collections, exported).ToArray();
            string catalogPath = Path.Combine(ProjectRoot(), CatalogAssetPath);
            File.WriteAllText(catalogPath, JsonUtility.ToJson(output, true));
            AssetDatabase.ImportAsset(CatalogAssetPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();
            return true;
        }
        catch (Exception exception)
        {
            SetStatus("导出失败：" + exception.Message, MessageType.Error);
            return false;
        }
    }

    private ForwardStrikeRemoteCatalogDocument LoadCatalogForExport()
    {
        string path = Path.Combine(ProjectRoot(), CatalogAssetPath);
        ForwardStrikeRemoteCatalogDocument result = File.Exists(path) ? JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(File.ReadAllText(path)) : new ForwardStrikeRemoteCatalogDocument();
        if (result == null) result = new ForwardStrikeRemoteCatalogDocument();
        if (result.articles == null) result.articles = new ForwardStrikeRemoteArticleMetadata[0];
        if (result.collections == null) result.collections = new ForwardStrikeRemoteCollectionMetadata[0];
        return result;
    }

    private static List<ForwardStrikeRemoteCollectionMetadata> MergeCollections(ForwardStrikeRemoteCollectionMetadata[] existing, List<ForwardStrikeRemoteCollectionMetadata> exported)
    {
        List<ForwardStrikeRemoteCollectionMetadata> result = new List<ForwardStrikeRemoteCollectionMetadata>();
        if (existing != null)
            for (int i = 0; i < existing.Length; i++)
            {
                if (existing[i] == null || ContainsCollectionId(exported, existing[i].collectionId) || string.IsNullOrWhiteSpace(existing[i].collectionUrl)) continue;
                result.Add(ToCatalogIndex(existing[i]));
            }
        result.AddRange(exported);
        return result;
    }

    private static bool ContainsCollectionId(List<ForwardStrikeRemoteCollectionMetadata> values, string id)
    {
        for (int i = 0; i < values.Count; i++) if (string.Equals(values[i].collectionId, id, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private ForwardStrikeRemoteCollectionMetadata ToMetadata(ArticleCollectionAsset asset)
    {
        return new ForwardStrikeRemoteCollectionMetadata
        {
            collectionId = asset.collectionId,
            title = asset.title,
            description = asset.description,
            category = asset.category,
            tags = asset.tags == null ? new string[0] : asset.tags.ToArray(),
            difficulty = Mathf.Clamp(asset.difficulty, 1, 5),
            showInMenu = asset.showInMenu,
            sortOrder = asset.sortOrder,
            menuDisplayType = string.IsNullOrWhiteSpace(asset.menuDisplayType) ? "recommended" : asset.menuDisplayType,
            menuSlot = asset.menuSlot,
            practiceCount = Mathf.Clamp(asset.practiceCount <= 0 ? 8 : asset.practiceCount, 1, 24),
            contentVersion = 1,
            articleIds = asset.articleIds == null ? new string[0] : asset.articleIds.ToArray()
        };
    }

    private static ForwardStrikeRemoteCollectionMetadata ToCatalogIndex(ForwardStrikeRemoteCollectionMetadata detail)
    {
        return new ForwardStrikeRemoteCollectionMetadata
        {
            collectionId = detail.collectionId,
            title = detail.title,
            description = detail.description,
            coverImageUrl = detail.coverImageUrl,
            category = detail.category,
            tags = detail.tags,
            difficulty = detail.difficulty,
            showInMenu = detail.showInMenu,
            sortOrder = detail.sortOrder,
            menuDisplayType = detail.menuDisplayType,
            menuSlot = detail.menuSlot,
            contentVersion = detail.contentVersion,
            practiceCount = detail.practiceCount <= 0 ? 8 : detail.practiceCount,
            collectionUrl = detail.collectionUrl,
            articleIds = new string[0]
        };
    }

    private string ExportCover(ArticleCollectionAsset asset)
    {
        if (asset.coverSprite == null) return string.Empty;
        string source = AssetDatabase.GetAssetPath(asset.coverSprite);
        if (string.IsNullOrWhiteSpace(source) || !File.Exists(Path.Combine(ProjectRoot(), source))) return string.Empty;
        string extension = Path.GetExtension(source);
        string targetRelative = CoverRuntimeFolder + "/" + SanitizeFileName(asset.collectionId) + extension;
        string target = Path.Combine(ProjectRoot(), targetRelative);
        File.Copy(Path.Combine(ProjectRoot(), source), target, true);
        AssetDatabase.ImportAsset(targetRelative, ImportAssetOptions.ForceUpdate);
        return "ForwardStrike/covers/" + SanitizeFileName(asset.collectionId) + extension;
    }

    private List<string> GetSelectedArticleIds()
    {
        List<string> ids = new List<string>();
        for (int i = 0; i < catalog.articles.Length; i++)
        {
            ForwardStrikeRemoteArticleMetadata article = catalog.articles[i];
            if (article == null || !selectedArticles[i] || string.IsNullOrWhiteSpace(article.articleId) || ContainsArticleId(ids, article.articleId)) continue;
            ids.Add(article.articleId);
        }
        return ids;
    }

    private List<ArticleCollectionAsset> FindCollectionAssets()
    {
        List<ArticleCollectionAsset> result = new List<ArticleCollectionAsset>();
        string[] guids = AssetDatabase.FindAssets("t:ArticleCollectionAsset", new[] { CollectionAssetFolder });
        for (int i = 0; i < guids.Length; i++)
        {
            ArticleCollectionAsset asset = AssetDatabase.LoadAssetAtPath<ArticleCollectionAsset>(AssetDatabase.GUIDToAssetPath(guids[i]));
            if (asset != null) result.Add(asset);
        }
        return result;
    }

    private string FindAssetPathById(string id)
    {
        List<ArticleCollectionAsset> assets = FindCollectionAssets();
        for (int i = 0; i < assets.Count; i++) if (string.Equals(assets[i].collectionId, id, StringComparison.OrdinalIgnoreCase)) return AssetDatabase.GetAssetPath(assets[i]);
        return string.Empty;
    }

    private void LoadExistingAsset()
    {
        string path = FindAssetPathById((collectionId ?? string.Empty).Trim());
        if (string.IsNullOrWhiteSpace(path)) { SetStatus("没有找到这个集合 ID 对应的 Asset。", MessageType.Warning); return; }
        ArticleCollectionAsset asset = AssetDatabase.LoadAssetAtPath<ArticleCollectionAsset>(path);
        if (asset == null) return;
        title = asset.title; description = asset.description; coverSprite = asset.coverSprite; category = asset.category;
        tagsText = asset.tags == null ? string.Empty : string.Join(",", asset.tags); difficulty = asset.difficulty; showInMenu = asset.showInMenu; sortOrder = asset.sortOrder; menuSlot = asset.menuSlot; practiceCount = asset.practiceCount <= 0 ? 8 : asset.practiceCount;
        menuTypeIndex = Array.IndexOf(menuTypes, asset.menuDisplayType); if (menuTypeIndex < 0) menuTypeIndex = 0;
        selectedArticles = new bool[catalog.articles.Length];
        for (int i = 0; i < catalog.articles.Length; i++) if (catalog.articles[i] != null && ContainsArticleId(asset.articleIds, catalog.articles[i].articleId)) selectedArticles[i] = true;
        SetStatus("已加载：" + path, MessageType.Info);
    }

    private void ClearForm()
    {
        collectionId = string.Empty; title = string.Empty; description = string.Empty; category = string.Empty; tagsText = string.Empty; coverSprite = null; difficulty = 1; showInMenu = true; sortOrder = 0; menuTypeIndex = 0; menuSlot = 0; practiceCount = 8;
        selectedArticles = new bool[catalog == null || catalog.articles == null ? 0 : catalog.articles.Length];
        SetStatus("表单已清空。", MessageType.Info);
    }

    private static bool ContainsArticleId(List<string> ids, string id) { if (ids == null) return false; for (int i = 0; i < ids.Count; i++) if (string.Equals(ids[i], id, StringComparison.OrdinalIgnoreCase)) return true; return false; }
    private static string[] ParseTags(string value) { if (string.IsNullOrWhiteSpace(value)) return new string[0]; string[] raw = value.Split(new[] { ',', '，', '、', ';', '；' }, StringSplitOptions.RemoveEmptyEntries); List<string> tags = new List<string>(); for (int i = 0; i < raw.Length; i++) { string tag = raw[i].Trim(); if (!string.IsNullOrWhiteSpace(tag) && !tags.Contains(tag)) tags.Add(tag); } return tags.ToArray(); }
    private static void EnsureFolders() { EnsureFolder("Assets/Data", "ArticleCollections"); Directory.CreateDirectory(Path.Combine(ProjectRoot(), CollectionRuntimeFolder)); Directory.CreateDirectory(Path.Combine(ProjectRoot(), CoverRuntimeFolder)); }
    private static void EnsureFolder(string parent, string child) { if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child); }
    private static string SanitizeFileName(string value) { foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid.ToString(), "_"); return value; }
    private static string ProjectRoot() { return Directory.GetParent(Application.dataPath).FullName; }
    private void SetStatus(string message, MessageType type) { statusMessage = message; statusType = type; Repaint(); }
}
#endif
