using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

public static class SentenceFocusArticleJsonImporter
{
    private const string JsonFolder = "Assets/Data/Articles/Json";
    private const string ContentFolder = "Assets/Data/Articles/SentenceFocusContent";

    [Serializable]
    private sealed class JsonDocument
    {
        public string articleId;
        public string title;
        public string authorName;
        public string dynasty;
        public string layout = SentenceFocusArticleData.DefaultLayoutId;
        public string originalText;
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

    [MenuItem("Sentence Focus/Import Article JSON", priority = 10)]
    private static void ImportSelectedJson()
    {
        string absolutePath = EditorUtility.OpenFilePanel(
            "选择 Sentence Focus 文章 JSON",
            Application.dataPath,
            "json");

        if (string.IsNullOrEmpty(absolutePath))
        {
            return;
        }

        string projectRoot = Directory.GetParent(Application.dataPath).FullName;
        if (!absolutePath.StartsWith(projectRoot, StringComparison.OrdinalIgnoreCase))
        {
            EditorUtility.DisplayDialog(
                "Sentence Focus 导入失败",
                "请先将 JSON 放入当前 Unity 项目的 Assets 文件夹内。",
                "确定");
            return;
        }

        string assetPath = ToAssetPath(absolutePath, projectRoot);
        if (ImportJsonAsset(assetPath))
        {
            EditorUtility.DisplayDialog("Sentence Focus 导入成功", assetPath, "确定");
        }
    }

    [MenuItem("Sentence Focus/Import All Article JSON", priority = 11)]
    private static void ImportAllJson()
    {
        EnsureFolders();
        string[] guids = AssetDatabase.FindAssets("t:TextAsset", new[] { JsonFolder });
        int imported = 0;
        int failed = 0;

        for (int i = 0; i < guids.Length; i++)
        {
            string assetPath = AssetDatabase.GUIDToAssetPath(guids[i]);
            if (!assetPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (ImportJsonAsset(assetPath)) imported++;
            else failed++;
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog(
            "Sentence Focus JSON 导入完成",
            "成功导入：" + imported + " 篇\n失败：" + failed + " 篇",
            "确定");
    }

    private static bool ImportJsonAsset(string assetPath)
    {
        TextAsset jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
        if (jsonAsset == null)
        {
            Debug.LogError("Sentence Focus JSON 不是有效的 TextAsset：" + assetPath);
            return false;
        }

        JsonDocument document;
        try
        {
            document = JsonUtility.FromJson<JsonDocument>(jsonAsset.text);
        }
        catch (Exception exception)
        {
            Debug.LogError("解析 Sentence Focus JSON 失败：" + assetPath + "\n" + exception.Message);
            return false;
        }

        string validationError;
        if (!Validate(document, assetPath, out validationError))
        {
            Debug.LogError(validationError);
            return false;
        }

        EnsureFolders();
        SentenceFocusArticleData data = CreateOrUpdateData(document);
        if (data == null)
        {
            return false;
        }

        EditorUtility.SetDirty(data);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("Sentence Focus JSON 导入成功：" + assetPath + " → " + AssetDatabase.GetAssetPath(data), data);
        return true;
    }

    private static bool Validate(JsonDocument document, string sourcePath, out string error)
    {
        error = string.Empty;
        if (document == null)
        {
            error = "Sentence Focus JSON 内容为空或格式无效：" + sourcePath;
            return false;
        }

        if (string.IsNullOrWhiteSpace(document.articleId))
        {
            error = "Sentence Focus JSON 缺少 articleId：" + sourcePath;
            return false;
        }

        if (string.IsNullOrWhiteSpace(document.layout))
        {
            document.layout = SentenceFocusArticleData.DefaultLayoutId;
        }
        else
        {
            document.layout = document.layout.Trim();
        }

        if (document.contentUnits == null || document.contentUnits.Count == 0)
        {
            error = "Sentence Focus JSON 缺少 contentUnits：" + sourcePath;
            return false;
        }

        if (document.sentences == null || document.sentences.Count == 0)
        {
            error = "Sentence Focus JSON 缺少 sentences：" + sourcePath;
            return false;
        }

        HashSet<int> indices = new HashSet<int>();
        for (int i = 0; i < document.contentUnits.Count; i++)
        {
            JsonContentUnit unit = document.contentUnits[i];
            if (unit == null || string.IsNullOrEmpty(unit.text))
            {
                error = "Sentence Focus JSON 存在空 contentUnit：" + sourcePath;
                return false;
            }

            if (!indices.Add(unit.articleIndex))
            {
                error = "Sentence Focus JSON 存在重复 articleIndex：" + unit.articleIndex;
                return false;
            }
        }

        return true;
    }

    private static SentenceFocusArticleData CreateOrUpdateData(JsonDocument document)
    {
        string assetPath = ContentFolder + "/SentenceFocusArticleData_" + SanitizeFileName(document.articleId) + ".asset";
        SentenceFocusArticleData data = AssetDatabase.LoadAssetAtPath<SentenceFocusArticleData>(assetPath);
        if (data == null)
        {
            data = ScriptableObject.CreateInstance<SentenceFocusArticleData>();
            AssetDatabase.CreateAsset(data, assetPath);
        }

        SerializedObject serialized = new SerializedObject(data);
        serialized.FindProperty("articleId").stringValue = document.articleId.Trim();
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

    private static void WriteContentUnits(SerializedProperty list, List<JsonContentUnit> source)
    {
        list.arraySize = source == null ? 0 : source.Count;
        if (source == null) return;

        for (int i = 0; i < source.Count; i++)
        {
            JsonContentUnit item = source[i];
            SerializedProperty target = list.GetArrayElementAtIndex(i);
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
            JsonSentenceRange item = source[i];
            SerializedProperty target = list.GetArrayElementAtIndex(i);
            target.FindPropertyRelative("startArticleIndex").intValue = item.startArticleIndex;
            target.FindPropertyRelative("endArticleIndex").intValue = item.endArticleIndex;
            target.FindPropertyRelative("text").stringValue = item.text ?? string.Empty;
        }
    }

    private static void EnsureFolders()
    {
        EnsureFolder("Assets/Data", "Articles");
        EnsureFolder("Assets/Data/Articles", "Json");
        EnsureFolder("Assets/Data/Articles", "SentenceFocusContent");
    }

    private static void EnsureFolder(string parent, string child)
    {
        if (!AssetDatabase.IsValidFolder(parent + "/" + child))
        {
            AssetDatabase.CreateFolder(parent, child);
        }
    }

    private static string ToAssetPath(string absolutePath, string projectRoot)
    {
        string normalizedRoot = projectRoot.Replace('\\', '/').TrimEnd('/');
        string normalizedPath = absolutePath.Replace('\\', '/');
        return normalizedPath.StartsWith(normalizedRoot, StringComparison.OrdinalIgnoreCase)
            ? normalizedPath.Substring(normalizedRoot.Length + 1)
            : string.Empty;
    }

    private static string SanitizeFileName(string value)
    {
        foreach (char invalid in Path.GetInvalidFileNameChars())
        {
            value = value.Replace(invalid.ToString(), "_");
        }
        return value;
    }
}
