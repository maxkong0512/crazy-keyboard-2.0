#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

/// <summary>
/// 将 Assets/Data/Articles/Json 下的单篇文章 JSON 导入为 ArticleData.asset，
/// 并自动创建或更新 Assets/Data/Articles/ArticleCatalog.asset 中的目录条目。
/// 该文件只在 Unity 编辑器中编译，不进入运行时构建。
/// </summary>
public static class ArticleJsonImporter
{
    private const string JsonFolder = "Assets/Data/Articles/Json";
    private const string ContentFolder = "Assets/Data/Articles/Content";
    private const string CatalogPath = "Assets/Data/Articles/ArticleCatalog.asset";
    private const string StyleCatalogPath = "Assets/Data/ArticledStyles/ArticleStyleCatalog.asset";

    [Serializable]
    private sealed class ArticleJsonDocument
    {
        public string articleId;
        public int contentVersion = 1;
        public string title;
        public string authorId;
        public string authorName;
        public string layout = "qiyan_jueju";
        public string dynasty;
        public string source;
        public List<string> tags = new List<string>();
        public int contentDifficulty = 1;
        public int estimatedCharacterCount;
        public int estimatedDurationSeconds;
        public string contentAddress;
        public string originalText;
        public List<ArticleJsonContentUnit> contentUnits = new List<ArticleJsonContentUnit>();
        public List<ArticleJsonSentenceRange> sentences = new List<ArticleJsonSentenceRange>();
    }

    [Serializable]
    private sealed class ArticleJsonContentUnit
    {
        public string text;
        public string standardPinyin;
        public bool isTypeable = true;
        public int articleIndex;
    }

    [Serializable]
    private sealed class ArticleJsonSentenceRange
    {
        public int startArticleIndex;
        public int endArticleIndex;
        public string text;
    }

    [MenuItem("CK 2.0/Import Article JSON", priority = 10)]
    private static void ImportSelectedJson()
    {
        string absolutePath = EditorUtility.OpenFilePanel(
            "选择文章 JSON",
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
                "文章导入失败",
                "请先将 JSON 放入当前 Unity 项目的 Assets 文件夹内。",
                "确定");
            return;
        }

        string assetPath = ToAssetPath(absolutePath, projectRoot);
        ImportJsonAsset(assetPath);
    }

    [MenuItem("CK 2.0/Import All Article JSON", priority = 11)]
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

            if (ImportJsonAsset(assetPath))
            {
                imported++;
            }
            else
            {
                failed++;
            }
        }

        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        EditorUtility.DisplayDialog(
            "文章 JSON 导入完成",
            "成功导入：" + imported + " 篇\n失败：" + failed + " 篇",
            "确定");
    }

    internal static bool ImportJsonAsset(string assetPath)
    {
        TextAsset jsonAsset = AssetDatabase.LoadAssetAtPath<TextAsset>(assetPath);
        if (jsonAsset == null)
        {
            Debug.LogError("文章 JSON 不是有效的 TextAsset：" + assetPath);
            return false;
        }

        ArticleJsonDocument document;
        try
        {
            document = JsonUtility.FromJson<ArticleJsonDocument>(jsonAsset.text);
        }
        catch (Exception exception)
        {
            Debug.LogError("解析文章 JSON 失败：" + assetPath + "\n" + exception.Message);
            return false;
        }

        string validationError;
        if (!ValidateDocument(document, assetPath, out validationError))
        {
            Debug.LogError(validationError);
            return false;
        }

        EnsureFolders();
        ArticleData articleData = CreateOrUpdateArticleData(document);
        if (articleData == null)
        {
            return false;
        }

        ArticleCatalog catalog = LoadOrCreateCatalog();
        if (catalog == null)
        {
            return false;
        }

        if (!UpsertCatalogEntry(catalog, document, articleData))
        {
            return false;
        }

        ArticleStyleCatalog styleCatalog = EnsureArticleStyleCatalogEntry(document.articleId);
        if (styleCatalog == null)
        {
            return false;
        }

        EditorUtility.SetDirty(articleData);
        EditorUtility.SetDirty(catalog);
        EditorUtility.SetDirty(styleCatalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("文章 JSON 导入成功：" + assetPath + " → " + document.articleId);
        return true;
    }

    private static bool ValidateDocument(
        ArticleJsonDocument document,
        string sourcePath,
        out string error)
    {
        error = string.Empty;
        if (document == null)
        {
            error = "文章 JSON 内容为空或格式无效：" + sourcePath;
            return false;
        }

        if (string.IsNullOrWhiteSpace(document.articleId))
        {
            error = "文章 JSON 缺少 articleId：" + sourcePath;
            return false;
        }

        if (document.contentVersion < 1)
        {
            error = "文章 JSON 的 contentVersion 必须大于等于 1：" + sourcePath;
            return false;
        }

        if (document.contentDifficulty < 1 || document.contentDifficulty > 5)
        {
            error = "文章 JSON 的 contentDifficulty 必须在 1 到 5 之间：" + sourcePath;
            return false;
        }

        if (string.IsNullOrWhiteSpace(document.layout))
        {
            document.layout = "qiyan_jueju";
        }
        else
        {
            document.layout = document.layout.Trim();
        }

        if (document.contentUnits == null)
        {
            document.contentUnits = new List<ArticleJsonContentUnit>();
        }

        HashSet<int> indices = new HashSet<int>();
        for (int i = 0; i < document.contentUnits.Count; i++)
        {
            ArticleJsonContentUnit unit = document.contentUnits[i];
            if (unit == null)
            {
                error = "文章 JSON 的 contentUnits 包含空单元，位置：" + i + "，文件：" + sourcePath;
                return false;
            }

            if (string.IsNullOrEmpty(unit.text))
            {
                error = "文章 JSON 的 contentUnits 存在空 text，位置：" + i + "，文件：" + sourcePath;
                return false;
            }

            if (!indices.Add(unit.articleIndex))
            {
                error = "文章 JSON 存在重复 articleIndex：" + unit.articleIndex + "，文件：" + sourcePath;
                return false;
            }
        }

        if (string.IsNullOrEmpty(document.originalText) && document.contentUnits.Count == 0)
        {
            error = "文章 JSON 必须至少提供 originalText 或 contentUnits：" + sourcePath;
            return false;
        }

        if (document.sentences == null || document.sentences.Count == 0)
        {
            document.sentences = BuildSentenceRanges(document.contentUnits);
        }

        return true;
    }

    private static ArticleData CreateOrUpdateArticleData(ArticleJsonDocument document)
    {
        string assetPath = ContentFolder + "/ArticleData_" + SanitizeFileName(document.articleId) + ".asset";
        ArticleData articleData = AssetDatabase.LoadAssetAtPath<ArticleData>(assetPath);
        if (articleData == null)
        {
            articleData = ScriptableObject.CreateInstance<ArticleData>();
            AssetDatabase.CreateAsset(articleData, assetPath);
        }

        SerializedObject serialized = new SerializedObject(articleData);
        serialized.FindProperty("articleId").stringValue = document.articleId.Trim();
        serialized.FindProperty("authorId").stringValue = document.authorId ?? string.Empty;
        serialized.FindProperty("layoutId").stringValue = string.IsNullOrWhiteSpace(document.layout) ? "qiyan_jueju" : document.layout.Trim();
        serialized.FindProperty("authorName").stringValue = document.authorName ?? string.Empty;
        serialized.FindProperty("originalText").stringValue = document.originalText ?? string.Empty;
        WriteContentUnits(serialized.FindProperty("contentUnits"), document.contentUnits);
        WriteSentences(serialized.FindProperty("sentences"), document.sentences);
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return articleData;
    }

    private static List<ArticleJsonSentenceRange> BuildSentenceRanges(List<ArticleJsonContentUnit> units)
    {
        List<ArticleJsonSentenceRange> ranges = new List<ArticleJsonSentenceRange>();
        if (units == null || units.Count == 0) return ranges;

        int start = -1;
        int end = -1;
        bool boundaryPending = false;
        StringBuilder text = new StringBuilder();

        for (int i = 0; i < units.Count; i++)
        {
            ArticleJsonContentUnit unit = units[i];
            if (unit == null || string.IsNullOrEmpty(unit.text)) continue;

            // 标点后遇到的连续标点仍归入当前句；空白换行也保留在当前句末。
            if (boundaryPending && !IsWhitespaceOnly(unit.text))
            {
                if (ContainsSentencePunctuation(unit.text))
                {
                    // 连续标点必须先并入上一句，再决定是否继续保持边界状态。
                }
                else
                {
                    AddSentenceRange(ranges, start, end, text);
                    start = -1;
                    end = -1;
                    text.Length = 0;
                    boundaryPending = false;
                }
            }

            if (start < 0) start = unit.articleIndex;
            end = unit.articleIndex;
            text.Append(unit.text);
            if (ContainsSentencePunctuation(unit.text)) boundaryPending = true;
        }

        AddSentenceRange(ranges, start, end, text);
        return ranges;
    }

    private static void AddSentenceRange(
        List<ArticleJsonSentenceRange> ranges,
        int start,
        int end,
        StringBuilder text)
    {
        if (start < 0 || end < start || text == null || text.Length == 0) return;
        ranges.Add(new ArticleJsonSentenceRange
        {
            startArticleIndex = start,
            endArticleIndex = end,
            text = text.ToString()
        });
    }

    private static bool IsWhitespaceOnly(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (!char.IsWhiteSpace(value[i])) return false;
        }
        return true;
    }

    private static bool ContainsSentencePunctuation(string value)
    {
        for (int i = 0; i < value.Length; i++)
        {
            if (IsSentencePunctuation(value[i])) return true;
        }
        return false;
    }

    private static bool IsSentencePunctuation(char value)
    {
        const string punctuation = "，。！？；：、,.!?;:；：‘’“”\\\"（）()【】[]《》〈〉「」『』—……";
        return punctuation.IndexOf(value) >= 0;
    }

    private static void WriteContentUnits(SerializedProperty list, List<ArticleJsonContentUnit> source)
    {
        list.arraySize = source == null ? 0 : source.Count;
        if (source == null)
        {
            return;
        }

        for (int i = 0; i < source.Count; i++)
        {
            ArticleJsonContentUnit sourceUnit = source[i];
            SerializedProperty element = list.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("text").stringValue = sourceUnit.text ?? string.Empty;
            element.FindPropertyRelative("standardPinyin").stringValue = sourceUnit.standardPinyin ?? string.Empty;
            element.FindPropertyRelative("isTypeable").boolValue = sourceUnit.isTypeable;
            element.FindPropertyRelative("articleIndex").intValue = sourceUnit.articleIndex;
        }
    }

    private static void WriteSentences(SerializedProperty list, List<ArticleJsonSentenceRange> source)
    {
        list.arraySize = source == null ? 0 : source.Count;
        if (source == null)
        {
            return;
        }

        for (int i = 0; i < source.Count; i++)
        {
            ArticleJsonSentenceRange sourceRange = source[i];
            SerializedProperty element = list.GetArrayElementAtIndex(i);
            element.FindPropertyRelative("startArticleIndex").intValue = sourceRange.startArticleIndex;
            element.FindPropertyRelative("endArticleIndex").intValue = sourceRange.endArticleIndex;
            element.FindPropertyRelative("text").stringValue = sourceRange.text ?? string.Empty;
        }
    }

    private static ArticleStyleCatalog EnsureArticleStyleCatalogEntry(string articleId)
    {
        if (string.IsNullOrWhiteSpace(articleId))
        {
            Debug.LogError("无法自动创建文章样式：articleId 为空。");
            return null;
        }

        ArticleStyleCatalog styleCatalog = AssetDatabase.LoadAssetAtPath<ArticleStyleCatalog>(StyleCatalogPath);
        if (styleCatalog == null)
        {
            string[] guids = AssetDatabase.FindAssets("t:ArticleStyleCatalog");
            if (guids.Length > 0)
            {
                styleCatalog = AssetDatabase.LoadAssetAtPath<ArticleStyleCatalog>(AssetDatabase.GUIDToAssetPath(guids[0]));
            }
        }

        if (styleCatalog == null)
        {
            Debug.LogError("未找到 ArticleStyleCatalog 资源，无法自动新增文章样式：" + articleId);
            return null;
        }

        if (styleCatalog.TryGetStyle(articleId, out ArticleStyleDefinition existing) &&
            existing != null &&
            string.Equals(existing.articleId, articleId.Trim(), StringComparison.Ordinal))
        {
            return styleCatalog;
        }

        ArticleStyleDefinition source = FindStyleTemplate(styleCatalog, articleId);
        ArticleStyleDefinition created = CloneStyleDefinition(source, articleId.Trim());
        styleCatalog.EditableStyles.Add(created);
        Debug.Log("已自动为文章创建 ArticleStyleCatalog 样式：" + articleId);
        return styleCatalog;
    }

    private static ArticleStyleDefinition FindStyleTemplate(ArticleStyleCatalog styleCatalog, string articleId)
    {
        string normalizedId = articleId.Trim();
        int suffixSeparator = normalizedId.LastIndexOf('_');
        string familyPrefix = suffixSeparator > 0 ? normalizedId.Substring(0, suffixSeparator) : normalizedId;

        for (int i = 0; i < styleCatalog.Styles.Count; i++)
        {
            ArticleStyleDefinition candidate = styleCatalog.Styles[i];
            if (candidate == null || string.IsNullOrWhiteSpace(candidate.articleId))
            {
                continue;
            }

            int candidateSeparator = candidate.articleId.LastIndexOf('_');
            string candidatePrefix = candidateSeparator > 0
                ? candidate.articleId.Substring(0, candidateSeparator)
                : candidate.articleId;
            if (string.Equals(candidatePrefix, familyPrefix, StringComparison.Ordinal))
            {
                return candidate;
            }
        }

        return styleCatalog.DefaultStyle;
    }

    private static ArticleStyleDefinition CloneStyleDefinition(ArticleStyleDefinition source, string articleId)
    {
        ArticleStyleDefinition created = new ArticleStyleDefinition();
        created.articleId = articleId;
        created.layoutAsset = null;

        if (source == null)
        {
            return created;
        }

        created.font = source.font;
        created.fontSize = source.fontSize;
        created.flowDirection = source.flowDirection;
        created.alignment = source.alignment;
        created.lineSpacing = source.lineSpacing;
        created.characterSpacing = source.characterSpacing;
        created.columnSpacing = source.columnSpacing;
        created.rowSpacing = source.rowSpacing;
        created.safeMargin = source.safeMargin;
        created.baseRowsPerColumn = source.baseRowsPerColumn;
        created.baseCharactersPerRow = source.baseCharactersPerRow;
        created.normalTextColor = source.normalTextColor;
        created.verifiedTextColor = source.verifiedTextColor;
        return created;
    }

    private static ArticleCatalog LoadOrCreateCatalog()
    {
        ArticleCatalog catalog = AssetDatabase.LoadAssetAtPath<ArticleCatalog>(CatalogPath);
        if (catalog != null)
        {
            return catalog;
        }

        catalog = ScriptableObject.CreateInstance<ArticleCatalog>();
        AssetDatabase.CreateAsset(catalog, CatalogPath);
        return catalog;
    }

    private static bool UpsertCatalogEntry(
        ArticleCatalog catalog,
        ArticleJsonDocument document,
        ArticleData articleData)
    {
        SerializedObject serialized = new SerializedObject(catalog);
        SerializedProperty articles = serialized.FindProperty("articles");
        if (articles == null)
        {
            Debug.LogError("ArticleCatalog 中找不到 articles 字段。请检查 ArticleCatalog.cs 的数据结构。\n" + CatalogPath);
            return false;
        }

        SerializedProperty entry = null;
        string normalizedId = document.articleId.Trim();
        for (int i = 0; i < articles.arraySize; i++)
        {
            SerializedProperty candidate = articles.GetArrayElementAtIndex(i);
            if (candidate.FindPropertyRelative("articleId").stringValue == normalizedId)
            {
                entry = candidate;
                break;
            }
        }

        if (entry == null)
        {
            int index = articles.arraySize;
            articles.InsertArrayElementAtIndex(index);
            entry = articles.GetArrayElementAtIndex(index);
        }

        entry.FindPropertyRelative("articleId").stringValue = normalizedId;
        entry.FindPropertyRelative("contentVersion").intValue = document.contentVersion;
        entry.FindPropertyRelative("title").stringValue = document.title ?? string.Empty;
        entry.FindPropertyRelative("authorId").stringValue = document.authorId ?? string.Empty;
        entry.FindPropertyRelative("authorName").stringValue = document.authorName ?? string.Empty;
        entry.FindPropertyRelative("dynasty").stringValue = document.dynasty ?? string.Empty;
        entry.FindPropertyRelative("source").stringValue = document.source ?? string.Empty;
        WriteStringList(entry.FindPropertyRelative("tags"), document.tags);
        entry.FindPropertyRelative("contentDifficulty").intValue = Mathf.Clamp(document.contentDifficulty, 1, 5);
        entry.FindPropertyRelative("estimatedCharacterCount").intValue = document.estimatedCharacterCount;
        entry.FindPropertyRelative("estimatedDurationSeconds").intValue = document.estimatedDurationSeconds;
        SerializedProperty localArticleData = entry.FindPropertyRelative("localArticleData");
        if (localArticleData != null)
        {
            localArticleData.objectReferenceValue = articleData;
        }
        entry.FindPropertyRelative("contentAddress").stringValue = document.contentAddress ?? string.Empty;
        serialized.ApplyModifiedPropertiesWithoutUndo();
        return true;
    }

    private static void WriteStringList(SerializedProperty list, List<string> source)
    {
        list.arraySize = source == null ? 0 : source.Count;
        if (source == null)
        {
            return;
        }

        for (int i = 0; i < source.Count; i++)
        {
            list.GetArrayElementAtIndex(i).stringValue = source[i] ?? string.Empty;
        }
    }

    private static void EnsureFolders()
    {
        EnsureFolder("Assets/Data");
        EnsureFolder("Assets/Data/Articles");
        EnsureFolder(JsonFolder);
        EnsureFolder(ContentFolder);
    }

    private static void EnsureFolder(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
        {
            return;
        }

        string parent = Path.GetDirectoryName(folderPath).Replace("\\", "/");
        string name = Path.GetFileName(folderPath);
        if (!AssetDatabase.IsValidFolder(parent))
        {
            EnsureFolder(parent);
        }

        AssetDatabase.CreateFolder(parent, name);
    }

    private static string ToAssetPath(string absolutePath, string projectRoot)
    {
        string relative = absolutePath.Substring(projectRoot.Length + 1).Replace("\\", "/");
        return relative;
    }

    private static string SanitizeFileName(string value)
    {
        char[] invalid = Path.GetInvalidFileNameChars();
        string result = value.Trim();
        for (int i = 0; i < invalid.Length; i++)
        {
            result = result.Replace(invalid[i].ToString(), "_");
        }

        return string.IsNullOrEmpty(result) ? "Article" : result;
    }
}

/// <summary>
/// 监听文章 JSON 的导入和修改。仅处理约定目录内的 .json 文件；删除 JSON 时不会删除已有 asset。
/// </summary>
public sealed class ArticleJsonAssetPostprocessor : AssetPostprocessor
{
    private static void OnPostprocessAllAssets(
        string[] importedAssets,
        string[] deletedAssets,
        string[] movedAssets,
        string[] movedFromAssetPaths)
    {
        bool importedArticleJson = false;
        for (int i = 0; i < importedAssets.Length; i++)
        {
            string assetPath = importedAssets[i].Replace("\\", "/");
            if (assetPath.StartsWith("Assets/Data/Articles/Json/", StringComparison.OrdinalIgnoreCase) &&
                assetPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            {
                importedArticleJson = ArticleJsonImporter.ImportJsonAsset(assetPath) || importedArticleJson;
            }
        }

        if (importedArticleJson)
        {
            AssetDatabase.SaveAssets();
        }
    }
}
#endif
