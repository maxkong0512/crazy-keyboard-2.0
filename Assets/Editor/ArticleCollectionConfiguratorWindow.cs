#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class ArticleCollectionConfiguratorWindow : EditorWindow
{
    private const string CatalogPath = "Assets/StreamingAssets/ForwardStrike/catalog.json";
    private ForwardStrikeRemoteCatalogDocument catalog;
    private int selectedCollectionIndex = -1;
    private Vector2 collectionScroll;
    private Vector2 articleScroll;
    private string articleFilter = string.Empty;
    private string status = string.Empty;

    [MenuItem("ForwardStrike/Collections/Create or Edit Collection", priority = 20)]
    [MenuItem("Crazy Keyboard/Article Collection Configurator", priority = 20)]
    public static void Open()
    {
        ArticleCollectionConfiguratorWindow window = GetWindow<ArticleCollectionConfiguratorWindow>("ForwardStrike 文章集合");
        window.minSize = new Vector2(980f, 600f);
        window.Show();
    }

    private void OnEnable() => LoadCatalog();

    private void OnGUI()
    {
        DrawHeader();
        if (catalog == null)
        {
            EditorGUILayout.HelpBox("找不到或无法解析 catalog.json。请先使用单篇文章导入器生成文章目录。", MessageType.Warning);
            if (GUILayout.Button("重新读取 catalog.json")) LoadCatalog();
            return;
        }

        EditorGUILayout.BeginHorizontal();
        DrawCollectionList();
        DrawCollectionDetails();
        EditorGUILayout.EndHorizontal();
    }

    private void DrawHeader()
    {
        EditorGUILayout.LabelField("文章集合配置器", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("集合只能从 catalog.json 中已经存在的单篇文章进行选择；本窗口不会创建或修改单篇文章。", EditorStyles.wordWrappedLabel);
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Button("新建集合", EditorStyles.toolbarButton, GUILayout.Width(80f))) CreateCollection();
        if (GUILayout.Button("保存 catalog.json", EditorStyles.toolbarButton, GUILayout.Width(120f))) SaveCatalog();
        if (GUILayout.Button("重新读取", EditorStyles.toolbarButton, GUILayout.Width(80f))) LoadCatalog();
        GUILayout.FlexibleSpace();
        GUILayout.Label(status, EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawCollectionList()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(270f));
        EditorGUILayout.LabelField("已有文章集合", EditorStyles.boldLabel);
        collectionScroll = EditorGUILayout.BeginScrollView(collectionScroll);
        if (catalog.collections != null)
        {
            for (int i = 0; i < catalog.collections.Length; i++)
            {
                ForwardStrikeRemoteCollectionMetadata collection = catalog.collections[i];
                if (collection == null) continue;
                string label = string.IsNullOrWhiteSpace(collection.title) ? collection.collectionId : collection.title;
                if (GUILayout.Button(label, i == selectedCollectionIndex ? EditorStyles.selectionRect : EditorStyles.label)) selectedCollectionIndex = i;
            }
        }
        EditorGUILayout.EndScrollView();
        if (selectedCollectionIndex >= 0 && GUILayout.Button("删除当前集合")) DeleteCollection();
        EditorGUILayout.EndVertical();
    }

    private void DrawCollectionDetails()
    {
        EditorGUILayout.BeginVertical();
        if (!TryGetSelectedCollection(out ForwardStrikeRemoteCollectionMetadata collection))
        {
            EditorGUILayout.HelpBox("请点击“新建集合”或选择左侧已有集合。", MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }

        EditorGUILayout.LabelField("集合信息", EditorStyles.boldLabel);
        collection.collectionId = EditorGUILayout.TextField("Collection ID", collection.collectionId);
        collection.title = EditorGUILayout.TextField("集合标题", collection.title);
        collection.description = EditorGUILayout.TextArea(collection.description ?? string.Empty, GUILayout.MinHeight(55f));
        collection.coverImageUrl = EditorGUILayout.TextField("封面 URL", collection.coverImageUrl);
        collection.category = EditorGUILayout.TextField("分类", collection.category);
        collection.difficulty = EditorGUILayout.IntSlider("难度", collection.difficulty, 1, 5);
        collection.showInMenu = EditorGUILayout.Toggle("在 Menu 展示", collection.showInMenu);
        collection.sortOrder = EditorGUILayout.IntField("展示排序", collection.sortOrder);
        DrawStringArray("标签", ref collection.tags);

        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("已选文章（顺序即播放顺序）", EditorStyles.boldLabel);
        DrawSelectedArticles(collection);
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("从已存在文章中选择", EditorStyles.boldLabel);
        articleFilter = EditorGUILayout.TextField("搜索", articleFilter);
        articleScroll = EditorGUILayout.BeginScrollView(articleScroll);
        DrawAvailableArticles(collection);
        EditorGUILayout.EndScrollView();

        List<string> errors = ValidateCollection(collection);
        for (int i = 0; i < errors.Count; i++) EditorGUILayout.HelpBox(errors[i], MessageType.Error);
        GUI.enabled = errors.Count == 0;
        if (GUILayout.Button("保存当前集合到 catalog.json")) SaveCatalog();
        GUI.enabled = true;
        EditorGUILayout.EndVertical();
    }

    private void DrawSelectedArticles(ForwardStrikeRemoteCollectionMetadata collection)
    {
        if (collection.articleIds == null) collection.articleIds = new string[0];
        for (int i = 0; i < collection.articleIds.Length; i++)
        {
            string id = collection.articleIds[i];
            string title = FindArticleTitle(id);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField((i + 1) + ". " + (string.IsNullOrWhiteSpace(title) ? id : title));
            if (GUILayout.Button("↑", GUILayout.Width(28f)) && i > 0) Swap(collection.articleIds, i, i - 1);
            if (GUILayout.Button("↓", GUILayout.Width(28f)) && i < collection.articleIds.Length - 1) Swap(collection.articleIds, i, i + 1);
            if (GUILayout.Button("移除", GUILayout.Width(45f))) RemoveAt(ref collection.articleIds, i);
            EditorGUILayout.EndHorizontal();
        }
        if (collection.articleIds.Length == 0) EditorGUILayout.HelpBox("至少选择一篇已经存在的文章。", MessageType.Warning);
    }

    private void DrawAvailableArticles(ForwardStrikeRemoteCollectionMetadata collection)
    {
        if (catalog.articles == null) return;
        for (int i = 0; i < catalog.articles.Length; i++)
        {
            ForwardStrikeRemoteArticleMetadata article = catalog.articles[i];
            if (article == null || Contains(collection.articleIds, article.articleId)) continue;
            if (!string.IsNullOrWhiteSpace(articleFilter) && !Contains(article.articleId, articleFilter) && !Contains(article.title, articleFilter)) continue;
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.IsNullOrWhiteSpace(article.title) ? article.articleId : article.title);
            if (GUILayout.Button("加入", GUILayout.Width(45f))) Append(ref collection.articleIds, article.articleId);
            EditorGUILayout.EndHorizontal();
        }
    }

    private void CreateCollection()
    {
        List<ForwardStrikeRemoteCollectionMetadata> collections = ToList(catalog.collections);
        ForwardStrikeRemoteCollectionMetadata collection = new ForwardStrikeRemoteCollectionMetadata
        {
            collectionId = "collection_" + Guid.NewGuid().ToString("N").Substring(0, 8),
            title = "新文章集合",
            description = string.Empty,
            category = "未分类",
            difficulty = 1,
            showInMenu = true,
            sortOrder = collections.Count,
            articleIds = new string[0],
            tags = new string[0]
        };
        collections.Add(collection);
        catalog.collections = collections.ToArray();
        selectedCollectionIndex = collections.Count - 1;
        status = "已创建未保存的集合";
        Repaint();
    }

    private void DeleteCollection()
    {
        if (!TryGetSelectedCollection(out ForwardStrikeRemoteCollectionMetadata collection)) return;
        if (!EditorUtility.DisplayDialog("删除文章集合", "只删除集合记录，不会删除集合中的单篇文章。确定继续吗？", "删除", "取消")) return;
        List<ForwardStrikeRemoteCollectionMetadata> collections = ToList(catalog.collections);
        collections.RemoveAt(selectedCollectionIndex);
        catalog.collections = collections.ToArray();
        selectedCollectionIndex = -1;
        SaveCatalog();
    }

    private void SaveCatalog()
    {
        List<string> errors = new List<string>();
        HashSet<string> collectionIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        if (catalog.collections != null)
        {
            for (int i = 0; i < catalog.collections.Length; i++)
            {
                ForwardStrikeRemoteCollectionMetadata collection = catalog.collections[i];
                if (collection == null) continue;
                errors.AddRange(ValidateCollection(collection, collectionIds));
            }
        }
        if (errors.Count > 0) { status = errors[0]; return; }
        string path = Path.Combine(ProjectRoot(), CatalogPath);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllText(path, JsonUtility.ToJson(catalog, true));
        AssetDatabase.ImportAsset(CatalogPath);
        status = "已保存 catalog.json";
        Repaint();
    }

    private void LoadCatalog()
    {
        string path = Path.Combine(ProjectRoot(), CatalogPath);
        if (!File.Exists(path)) { catalog = null; return; }
        try { catalog = JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(File.ReadAllText(path)); }
        catch (Exception exception) { Debug.LogError("读取 catalog.json 失败：" + exception.Message); catalog = null; }
        if (catalog == null) catalog = new ForwardStrikeRemoteCatalogDocument();
        if (catalog.articles == null) catalog.articles = new ForwardStrikeRemoteArticleMetadata[0];
        if (catalog.collections == null) catalog.collections = new ForwardStrikeRemoteCollectionMetadata[0];
        selectedCollectionIndex = catalog.collections.Length > 0 ? 0 : -1;
        status = "已读取 catalog.json";
    }

    private List<string> ValidateCollection(ForwardStrikeRemoteCollectionMetadata collection) => ValidateCollection(collection, new HashSet<string>(StringComparer.OrdinalIgnoreCase));
    private List<string> ValidateCollection(ForwardStrikeRemoteCollectionMetadata collection, HashSet<string> collectionIds)
    {
        List<string> errors = new List<string>();
        if (collection == null) return errors;
        if (string.IsNullOrWhiteSpace(collection.collectionId)) errors.Add("Collection ID 不能为空。");
        else if (!collectionIds.Add(collection.collectionId)) errors.Add("Collection ID 重复：" + collection.collectionId);
        if (string.IsNullOrWhiteSpace(collection.title)) errors.Add("集合标题不能为空：" + collection.collectionId);
        if (collection.articleIds == null || collection.articleIds.Length == 0) errors.Add("集合至少需要一篇已存在的文章：" + collection.collectionId);
        else
        {
            HashSet<string> seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < collection.articleIds.Length; i++)
            {
                string id = collection.articleIds[i];
                if (!seen.Add(id)) errors.Add("集合中文章 ID 重复：" + id);
                if (FindArticle(id) == null) errors.Add("集合引用了不存在的文章：" + id);
            }
        }
        return errors;
    }

    private bool TryGetSelectedCollection(out ForwardStrikeRemoteCollectionMetadata collection)
    {
        collection = null;
        if (catalog == null || catalog.collections == null || selectedCollectionIndex < 0 || selectedCollectionIndex >= catalog.collections.Length) return false;
        collection = catalog.collections[selectedCollectionIndex];
        return collection != null;
    }

    private ForwardStrikeRemoteArticleMetadata FindArticle(string id)
    {
        if (catalog.articles == null) return null;
        for (int i = 0; i < catalog.articles.Length; i++) if (catalog.articles[i] != null && string.Equals(catalog.articles[i].articleId, id, StringComparison.Ordinal)) return catalog.articles[i];
        return null;
    }

    private string FindArticleTitle(string id) { ForwardStrikeRemoteArticleMetadata article = FindArticle(id); return article == null ? string.Empty : article.title; }
    private static List<ForwardStrikeRemoteCollectionMetadata> ToList(ForwardStrikeRemoteCollectionMetadata[] values) => values == null ? new List<ForwardStrikeRemoteCollectionMetadata>() : new List<ForwardStrikeRemoteCollectionMetadata>(values);
    private static void Append(ref string[] values, string value) { List<string> list = values == null ? new List<string>() : new List<string>(values); list.Add(value); values = list.ToArray(); }
    private static void RemoveAt(ref string[] values, int index) { List<string> list = new List<string>(values); list.RemoveAt(index); values = list.ToArray(); }
    private static void Swap(string[] values, int first, int second) { string value = values[first]; values[first] = values[second]; values[second] = value; }
    private static bool Contains(string[] values, string value) { if (values == null) return false; for (int i = 0; i < values.Length; i++) if (string.Equals(values[i], value, StringComparison.Ordinal)) return true; return false; }
    private static bool Contains(string value, string query) => !string.IsNullOrEmpty(value) && value.IndexOf(query, StringComparison.OrdinalIgnoreCase) >= 0;
    private static string ProjectRoot() => Directory.GetParent(Application.dataPath).FullName;
    private static void DrawStringArray(string label, ref string[] values) { EditorGUILayout.LabelField(label); string joined = EditorGUILayout.TextField("用逗号分隔", values == null ? string.Empty : string.Join(",", values)); values = joined.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries); for (int i = 0; i < values.Length; i++) values[i] = values[i].Trim(); }
}
#endif
