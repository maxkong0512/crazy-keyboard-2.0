#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class ForwardStrikeCollectionCreatorWindow : EditorWindow
{
    private const string CatalogAssetPath = "Assets/StreamingAssets/ForwardStrike/catalog.json";

    private string collectionId = string.Empty;
    private string title = string.Empty;
    private string description = string.Empty;
    private string coverImageUrl = string.Empty;
    private string category = string.Empty;
    private string tagsText = string.Empty;
    private int difficulty = 1;
    private bool showInMenu = true;
    private int sortOrder;
    private int menuTypeIndex;
    private int menuSlot;
    private string[] menuTypes = { "recommended", "fixed", "serverFeatured" };
    private Vector2 scrollPosition;
    private ForwardStrikeRemoteCatalogDocument catalog;
    private bool[] selectedArticles = new bool[0];
    private string statusMessage = string.Empty;
    private MessageType statusType = MessageType.Info;

    [MenuItem("ForwardStrike/Collections/Create Collection", priority = 20)]
    public static void Open()
    {
        ForwardStrikeCollectionCreatorWindow window = GetWindow<ForwardStrikeCollectionCreatorWindow>("Create Article Collection");
        window.minSize = new Vector2(620f, 620f);
        window.Show();
    }

    private void OnEnable()
    {
        LoadCatalog();
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("文章集合创建器", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("集合只能从 catalog.json 中已经存在的单篇文章创建。保存后会自动更新 catalog.json。", MessageType.Info);

        EditorGUILayout.BeginHorizontal();
        if (GUILayout.Button("重新读取 catalog.json", GUILayout.Height(24f))) LoadCatalog();
        if (GUILayout.Button("清空表单", GUILayout.Height(24f))) ClearForm();
        EditorGUILayout.EndHorizontal();

        if (catalog == null)
        {
            EditorGUILayout.HelpBox("无法读取 catalog.json，请先导入至少一篇文章。", MessageType.Error);
            return;
        }

        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);
        EditorGUILayout.Space(4f);
        collectionId = EditorGUILayout.TextField(new GUIContent("集合 ID", "必须唯一，例如 classics_001"), collectionId);
        title = EditorGUILayout.TextField("集合标题", title);
        description = EditorGUILayout.TextField("集合简介", description);
        coverImageUrl = EditorGUILayout.TextField(new GUIContent("封面地址", "本地或服务器封面地址；可以暂时为空"), coverImageUrl);
        category = EditorGUILayout.TextField("分类", category);
        tagsText = EditorGUILayout.TextField(new GUIContent("标签", "使用逗号分隔，例如 古文,经典"), tagsText);
        difficulty = EditorGUILayout.IntSlider("难度", difficulty, 1, 5);
        showInMenu = EditorGUILayout.Toggle("在 Menu 展示", showInMenu);
        sortOrder = EditorGUILayout.IntField("推荐排序", sortOrder);
        menuTypeIndex = EditorGUILayout.Popup(new GUIContent("菜单展示类型"), menuTypeIndex, menuTypes);
        menuSlot = EditorGUILayout.IntField(new GUIContent("菜单槽位", "Album1 使用 serverFeatured 或槽位 1；固定集合通常由 Menu Inspector 配置"), menuSlot);

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("选择文章", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("勾选已有单篇文章。保存后会按这里的顺序写入 articleIds。", MessageType.None);
        DrawArticleSelection();

        EditorGUILayout.Space(10f);
        GUI.backgroundColor = new Color(0.55f, 0.85f, 0.55f);
        if (GUILayout.Button("创建 / 更新文章集合", GUILayout.Height(32f))) SaveCollection();
        GUI.backgroundColor = Color.white;
        EditorGUILayout.EndScrollView();

        if (!string.IsNullOrWhiteSpace(statusMessage)) EditorGUILayout.HelpBox(statusMessage, statusType);
    }

    private void DrawArticleSelection()
    {
        if (catalog.articles == null || catalog.articles.Length == 0)
        {
            EditorGUILayout.HelpBox("当前 catalog.json 中没有单篇文章。请先使用 ForwardStrike/Articles/Import Single Article JSON。", MessageType.Warning);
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
        string absolutePath = Path.Combine(ProjectRoot(), CatalogAssetPath);
        if (!File.Exists(absolutePath))
        {
            catalog = new ForwardStrikeRemoteCatalogDocument();
            selectedArticles = new bool[0];
            SetStatus("找不到 catalog.json：" + CatalogAssetPath, MessageType.Error);
            return;
        }

        try
        {
            catalog = JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(File.ReadAllText(absolutePath));
            if (catalog == null) catalog = new ForwardStrikeRemoteCatalogDocument();
            if (catalog.articles == null) catalog.articles = new ForwardStrikeRemoteArticleMetadata[0];
            if (catalog.collections == null) catalog.collections = new ForwardStrikeRemoteCollectionMetadata[0];
            selectedArticles = new bool[catalog.articles.Length];
            SetStatus("已读取 " + catalog.articles.Length + " 篇文章和 " + catalog.collections.Length + " 个集合。", MessageType.Info);
        }
        catch (Exception exception)
        {
            catalog = null;
            selectedArticles = new bool[0];
            SetStatus("读取 catalog.json 失败：" + exception.Message, MessageType.Error);
        }
    }

    private void SaveCollection()
    {
        string normalizedId = (collectionId ?? string.Empty).Trim();
        string normalizedTitle = (title ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalizedId)) { SetStatus("集合 ID 不能为空。", MessageType.Error); return; }
        if (string.IsNullOrWhiteSpace(normalizedTitle)) { SetStatus("集合标题不能为空。", MessageType.Error); return; }
        if (catalog == null || catalog.articles == null) { SetStatus("当前没有可用的文章目录。", MessageType.Error); return; }

        List<string> articleIds = new List<string>();
        for (int i = 0; i < catalog.articles.Length; i++)
        {
            if (!selectedArticles[i] || catalog.articles[i] == null || string.IsNullOrWhiteSpace(catalog.articles[i].articleId)) continue;
            if (!ContainsArticleId(articleIds, catalog.articles[i].articleId)) articleIds.Add(catalog.articles[i].articleId);
        }
        if (articleIds.Count == 0) { SetStatus("至少选择一篇文章。", MessageType.Error); return; }

        ForwardStrikeRemoteCollectionMetadata entry = FindCollection(normalizedId);
        if (entry == null)
        {
            entry = new ForwardStrikeRemoteCollectionMetadata { collectionId = normalizedId };
            List<ForwardStrikeRemoteCollectionMetadata> collections = new List<ForwardStrikeRemoteCollectionMetadata>(catalog.collections ?? new ForwardStrikeRemoteCollectionMetadata[0]);
            collections.Add(entry);
            catalog.collections = collections.ToArray();
        }

        entry.title = normalizedTitle;
        entry.description = (description ?? string.Empty).Trim();
        entry.coverImageUrl = (coverImageUrl ?? string.Empty).Trim();
        entry.category = (category ?? string.Empty).Trim();
        entry.tags = ParseTags(tagsText);
        entry.difficulty = Mathf.Clamp(difficulty, 1, 5);
        entry.showInMenu = showInMenu;
        entry.sortOrder = sortOrder;
        entry.menuDisplayType = menuTypes[Mathf.Clamp(menuTypeIndex, 0, menuTypes.Length - 1)];
        entry.menuSlot = menuSlot;
        entry.articleIds = articleIds.ToArray();

        string absolutePath = Path.Combine(ProjectRoot(), CatalogAssetPath);
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(absolutePath));
            File.WriteAllText(absolutePath, JsonUtility.ToJson(catalog, true));
            AssetDatabase.ImportAsset(CatalogAssetPath, ImportAssetOptions.ForceUpdate);
            AssetDatabase.Refresh();
            SetStatus("集合已保存并更新 catalog.json：" + normalizedId, MessageType.Info);
        }
        catch (Exception exception)
        {
            SetStatus("保存 catalog.json 失败：" + exception.Message, MessageType.Error);
        }
    }

    private ForwardStrikeRemoteCollectionMetadata FindCollection(string id)
    {
        if (catalog.collections == null) return null;
        for (int i = 0; i < catalog.collections.Length; i++)
        {
            ForwardStrikeRemoteCollectionMetadata entry = catalog.collections[i];
            if (entry != null && string.Equals(entry.collectionId, id, StringComparison.OrdinalIgnoreCase)) return entry;
        }
        return null;
    }

    private static bool ContainsArticleId(List<string> articleIds, string articleId)
    {
        for (int i = 0; i < articleIds.Count; i++)
            if (string.Equals(articleIds[i], articleId, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private void ClearForm()
    {
        collectionId = string.Empty;
        title = string.Empty;
        description = string.Empty;
        coverImageUrl = string.Empty;
        category = string.Empty;
        tagsText = string.Empty;
        difficulty = 1;
        showInMenu = true;
        sortOrder = 0;
        menuTypeIndex = 0;
        menuSlot = 0;
        selectedArticles = new bool[catalog == null || catalog.articles == null ? 0 : catalog.articles.Length];
        SetStatus("表单已清空。", MessageType.Info);
    }

    private static string[] ParseTags(string value)
    {
        if (string.IsNullOrWhiteSpace(value)) return new string[0];
        string[] raw = value.Split(new[] { ',', '，', ';', '；' }, StringSplitOptions.RemoveEmptyEntries);
        List<string> tags = new List<string>();
        for (int i = 0; i < raw.Length; i++)
        {
            string tag = raw[i].Trim();
            if (!string.IsNullOrWhiteSpace(tag) && !tags.Contains(tag)) tags.Add(tag);
        }
        return tags.ToArray();
    }

    private void SetStatus(string message, MessageType type)
    {
        statusMessage = message;
        statusType = type;
        Repaint();
    }

    private static string ProjectRoot()
    {
        return Directory.GetParent(Application.dataPath).FullName;
    }
}
#endif
