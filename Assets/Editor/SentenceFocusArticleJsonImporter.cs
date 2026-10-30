#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class SentenceFocusArticleJsonImporter
{
    private const string ContentFolder = "Assets/Data/Articles/SentenceFocusContent";
    private const string RuntimeArticleFolder = "Assets/StreamingAssets/ForwardStrike/articles";
    private const string JsonFolder = RuntimeArticleFolder;
    private const string CatalogPath = "Assets/StreamingAssets/ForwardStrike/catalog.json";

    [Serializable]
    private sealed class JsonDocument
    {
        public string articleId;
        public int contentVersion = 1;
        public string title;
        public string authorName;
        public string dynasty;
        public string layout = SentenceFocusArticleData.DefaultLayoutId;
        public string originalText;
        public string[] tags = new string[0];
        public int contentDifficulty = 1;
        public int estimatedCharacterCount;
        public int estimatedDurationSeconds;
        public List<JsonContentUnit> contentUnits = new List<JsonContentUnit>();
        public List<JsonSentenceRange> sentences = new List<JsonSentenceRange>();
    }

    [Serializable]
    private sealed class JsonContentUnit
    {
        public string text;
        public string standardPinyin;
        public bool isTypeable = true;
        public int articleIndex;
    }

    [Serializable]
    private sealed class JsonSentenceRange
    {
        public int startArticleIndex;
        public int endArticleIndex;
        public string text;
    }

    [MenuItem("ForwardStrike/Articles/Import Single Article JSON", priority = 10)]
    private static void ImportSelectedJson()
    {
        string absolutePath = EditorUtility.OpenFilePanel("选择 StreamingAssets 中的单篇文章 JSON", Path.Combine(ProjectRoot(), RuntimeArticleFolder), "json");
        if (string.IsNullOrEmpty(absolutePath)) return;
        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        string runtimeFolder = Path.Combine(projectRoot, RuntimeArticleFolder).Replace('\\', '/').TrimEnd('/');
        string normalizedPath = absolutePath.Replace('\\', '/');
        if (!normalizedPath.StartsWith(runtimeFolder + "/", StringComparison.OrdinalIgnoreCase))
        {
            EditorUtility.DisplayDialog("导入失败", "请先将 JSON 放入 Assets/StreamingAssets/ForwardStrike/articles 文件夹内。", "确定");
            return;
        }
        string assetPath = ToAssetPath(absolutePath, projectRoot);
        if (ImportJsonAsset(assetPath)) EditorUtility.DisplayDialog("单篇文章导入成功", assetPath + "\n已更新 catalog.json 的 articles。", "确定");
    }

    [MenuItem("ForwardStrike/Articles/Import All Article JSON", priority = 11)]
    private static void ImportAllJson()
    {
        EnsureFolders();
        string[] guids = AssetDatabase.FindAssets("t:TextAsset", new[] { JsonFolder });
        int imported = 0;
        int failed = 0;
        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (assetPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                if (ImportJsonAsset(assetPath)) imported++; else failed++;
            }
        }
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog("单篇文章批量导入完成", "成功：" + imported + " 篇\n失败：" + failed + " 篇\n集合未被自动修改。", "确定");
    }

    [MenuItem("Sentence Focus/Import Article JSON", priority = 10)]
    private static void LegacyImportSelectedJson() => ImportSelectedJson();

    [MenuItem("Sentence Focus/Import All Article JSON", priority = 11)]
    private static void LegacyImportAllJson() => ImportAllJson();

    private static bool ImportJsonAsset(string assetPath)
    {
        TextAsset jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
        if (jsonAsset == null) { Debug.LogError("文章 JSON 不是有效的 TextAsset：" + assetPath); return false; }
        JsonDocument document;
        try { document = JsonUtility.FromJson<JsonDocument>(jsonAsset.text); }
        catch (Exception exception) { Debug.LogError("解析文章 JSON 失败：" + assetPath + "\n" + exception.Message); return false; }
        string error = string.Empty;
        if (!Validate(document, assetPath, out error)) { Debug.LogError(error); return false; }

        EnsureFolders();
        SentenceFocusArticleData data = CreateOrUpdateData(document);
        if (data == null || !UpdateRuntimeSource(jsonAsset.text, document, out error))
        {
            Debug.LogError(string.IsNullOrEmpty(error) ? "更新运行时文章资源失败：" + assetPath : error);
            return false;
        }
        if (!UpdateCatalogArticle(document, out error)) { Debug.LogError(error); return false; }
        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("ForwardStrike 单篇文章导入成功：" + assetPath + " → " + AssetDatabase.GetAssetPath(data), data);
        return true;
    }

    private static bool Validate(JsonDocument document, string sourcePath, out string error)
    {
        error = string.Empty;
        if (document == null) { error = "文章 JSON 内容为空或格式无效：" + sourcePath; return false; }
        if (string.IsNullOrWhiteSpace(document.articleId)) { error = "文章 JSON 缺少 articleId：" + sourcePath; return false; }
        document.articleId = document.articleId.Trim();
        if (string.IsNullOrWhiteSpace(document.layout)) document.layout = SentenceFocusArticleData.DefaultLayoutId;
        if (document.contentUnits == null || document.contentUnits.Count == 0) { error = "文章 JSON 缺少 contentUnits：" + sourcePath; return false; }
        if (document.sentences == null || document.sentences.Count == 0) { error = "文章 JSON 缺少 sentences：" + sourcePath; return false; }
        HashSet<int> indices = new HashSet<int>();
        for (int i = 0; i < document.contentUnits.Count; i++)
        {
            JsonContentUnit unit = document.contentUnits[i];
            if (unit == null || string.IsNullOrEmpty(unit.text)) { error = "文章 JSON 存在空 contentUnit：" + sourcePath; return false; }
            if (!indices.Add(unit.articleIndex)) { error = "文章 JSON 存在重复 articleIndex：" + unit.articleIndex; return false; }
        }
        return true;
    }

    private static SentenceFocusArticleData CreateOrUpdateData(JsonDocument document)
    {
        string assetPath = ContentFolder + "/SentenceFocusArticleData_" + SanitizeFileName(document.articleId) + ".asset";
        SentenceFocusArticleData data = AssetDatabase.LoadAssetAtPath<SentenceFocusArticleData>(assetPath);
        if (data == null) { data = ScriptableObject.CreateInstance<SentenceFocusArticleData>(); AssetDatabase.CreateAsset(data, assetPath); }
        SerializedObject serialized = new SerializedObject(data);
        serialized.FindProperty("articleId").stringValue = document.articleId;
        serialized.FindProperty("title").stringValue = document.title ?? string.Empty;
        serialized.FindProperty("authorName").stringValue = document.authorName ?? string.Empty;
        serialized.FindProperty("dynasty").stringValue = document.dynasty ?? string.Empty;
        serialized.FindProperty("layoutId").stringValue = document.layout;
        serialized.FindProperty("originalText").stringValue = document.originalText ?? string.Empty;
        WriteContentUnits(serialized.FindProperty("contentUnits"), document.contentUnits);
        WriteSentences(serialized.FindProperty("sentences"), document.sentences);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return data;
    }

    private static bool UpdateRuntimeSource(string json, JsonDocument document, out string error)
    {
        error = string.Empty;
        try
        {
            string path = Path.Combine(ProjectRoot(), RuntimeArticleFolder, SanitizeFileName(document.articleId) + ".json");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, json);
            AssetDatabase.ImportAsset(ToAssetPath(path, ProjectRoot()));
            return true;
        }
        catch (Exception exception) { error = "复制运行时文章 JSON 失败：" + exception.Message; return false; }
    }

    private static bool UpdateCatalogArticle(JsonDocument document, out string error)
    {
        error = string.Empty;
        try
        {
            string path = Path.Combine(ProjectRoot(), CatalogPath);
            ForwardStrikeRemoteCatalogDocument catalog = File.Exists(path)
                ? JsonUtility.FromJson<ForwardStrikeRemoteCatalogDocument>(File.ReadAllText(path))
                : new ForwardStrikeRemoteCatalogDocument();
            if (catalog == null) catalog = new ForwardStrikeRemoteCatalogDocument();
            List<ForwardStrikeRemoteArticleMetadata> articles = catalog.articles == null
                ? new List<ForwardStrikeRemoteArticleMetadata>() : new List<ForwardStrikeRemoteArticleMetadata>(catalog.articles);
            ForwardStrikeRemoteArticleMetadata entry = articles.Find(item => item != null && string.Equals(item.articleId, document.articleId, StringComparison.Ordinal));
            if (entry == null) { entry = new ForwardStrikeRemoteArticleMetadata(); articles.Add(entry); }
            entry.articleId = document.articleId;
            entry.title = document.title ?? string.Empty;
            entry.authorName = document.authorName ?? string.Empty;
            entry.dynasty = document.dynasty ?? string.Empty;
            entry.tags = document.tags ?? new string[0];
            entry.contentVersion = Mathf.Max(1, document.contentVersion);
            entry.contentUrl = "ForwardStrike/articles/" + SanitizeFileName(document.articleId) + ".json";
            catalog.articles = articles.ToArray();
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllText(path, JsonUtility.ToJson(catalog, true));
            AssetDatabase.ImportAsset(CatalogPath);
            return true;
        }
        catch (Exception exception) { error = "更新 catalog.json 失败：" + exception.Message; return false; }
    }

    private static void WriteContentUnits(SerializedProperty list, List<JsonContentUnit> source)
    {
        list.arraySize = source == null ? 0 : source.Count;
        if (source == null) return;
        for (int i = 0; i < source.Count; i++)
        {
            JsonContentUnit item = source[i]; SerializedProperty target = list.GetArrayElementAtIndex(i);
            target.FindPropertyRelative("text").stringValue = item.text ?? string.Empty;
            target.FindPropertyRelative("standardPinyin").stringValue = item.standardPinyin ?? string.Empty;
            target.FindPropertyRelative("isTypeable").boolValue = item.isTypeable;
            target.FindPropertyRelative("articleIndex").intValue = item.articleIndex;
        }
    }

    private static void WriteSentences(SerializedProperty list, List<JsonSentenceRange> source)
    {
        list.arraySize = source == null ? 0 : source.Count;
        if (source == null) return;
        for (int i = 0; i < source.Count; i++)
        {
            JsonSentenceRange item = source[i]; SerializedProperty target = list.GetArrayElementAtIndex(i);
            target.FindPropertyRelative("startArticleIndex").intValue = item.startArticleIndex;
            target.FindPropertyRelative("endArticleIndex").intValue = item.endArticleIndex;
            target.FindPropertyRelative("text").stringValue = item.text ?? string.Empty;
        }
    }

    private static void EnsureFolders()
    {
        EnsureFolder("Assets/Data", "Articles"); EnsureFolder("Assets/Data/Articles", "SentenceFocusContent");
        Directory.CreateDirectory(Path.Combine(ProjectRoot(), RuntimeArticleFolder));
        Directory.CreateDirectory(Path.Combine(ProjectRoot(), "Assets/StreamingAssets/ForwardStrike"));
    }

    private static void EnsureFolder(string parent, string child) { if (!AssetDatabase.IsValidFolder(parent + "/" + child)) AssetDatabase.CreateFolder(parent, child); }
    private static string ProjectRoot() => Directory.GetParent(Application.dataPath).FullName;
    private static string ToAssetPath(string absolutePath, string projectRoot) { string root = projectRoot.Replace('\\', '/').TrimEnd('/'); string path = absolutePath.Replace('\\', '/'); return path.StartsWith(root, StringComparison.OrdinalIgnoreCase) ? path.Substring(root.Length + 1) : string.Empty; }
    private static string SanitizeFileName(string value) { foreach (char invalid in Path.GetInvalidFileNameChars()) value = value.Replace(invalid.ToString(), "_"); return value; }
}
#endif
