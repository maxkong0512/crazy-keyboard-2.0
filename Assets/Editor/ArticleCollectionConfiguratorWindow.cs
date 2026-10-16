#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class ArticleCollectionConfiguratorWindow : EditorWindow
{
    private ArticleCatalog articleCatalog;
    private SerializedObject catalogObject;
    private SerializedProperty articlesProperty;
    private SerializedProperty collectionsProperty;
    private int selectedCollectionIndex = -1;
    private Vector2 collectionScroll;
    private Vector2 detailScroll;
    private string articleFilter = string.Empty;

    [MenuItem("Crazy Keyboard/Article Collection Configurator")]
    public static void Open()
    {
        ArticleCollectionConfiguratorWindow window = GetWindow<ArticleCollectionConfiguratorWindow>("文章集合配置器");
        window.minSize = new Vector2(920f, 560f);
        window.Show();
    }

    private void OnGUI()
    {
        DrawCatalogSelector();
        if (articleCatalog == null) return;

        EnsureSerializedObject();
        catalogObject.Update();
        DrawToolbar();

        EditorGUILayout.BeginHorizontal();
        DrawCollectionList();
        DrawCollectionDetails();
        EditorGUILayout.EndHorizontal();

        if (catalogObject.ApplyModifiedProperties())
        {
            EditorUtility.SetDirty(articleCatalog);
            AssetDatabase.SaveAssets();
        }
    }

    private void DrawCatalogSelector()
    {
        EditorGUI.BeginChangeCheck();
        articleCatalog = (ArticleCatalog)EditorGUILayout.ObjectField(
            new GUIContent("ArticleCatalog.asset", "单篇文章和文章集合的统一记录器"),
            articleCatalog,
            typeof(ArticleCatalog),
            false);
        if (EditorGUI.EndChangeCheck())
        {
            catalogObject = null;
            selectedCollectionIndex = -1;
        }

        if (articleCatalog == null)
        {
            EditorGUILayout.HelpBox(
                "请将 Assets/Data/Articles/ArticleCatalog.asset 拖到这里，或先选中该资产后重新打开配置器。",
                MessageType.Info);
        }
    }

    private void EnsureSerializedObject()
    {
        if (catalogObject != null && catalogObject.targetObject == articleCatalog) return;
        catalogObject = new SerializedObject(articleCatalog);
        articlesProperty = catalogObject.FindProperty("articles");
        collectionsProperty = catalogObject.FindProperty("collections");
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Button("新建文章集合", EditorStyles.toolbarButton, GUILayout.Width(110f)))
        {
            collectionsProperty.arraySize++;
            selectedCollectionIndex = collectionsProperty.arraySize - 1;
            SerializedProperty collection = GetSelectedCollection();
            collection.FindPropertyRelative("collectionId").stringValue = "collection_" + selectedCollectionIndex;
            collection.FindPropertyRelative("title").stringValue = "新文章集合";
            collection.FindPropertyRelative("description").stringValue = string.Empty;
            collection.FindPropertyRelative("category").stringValue = string.Empty;
            collection.FindPropertyRelative("showInMenu").boolValue = true;
            collection.FindPropertyRelative("difficulty").intValue = 1;
        }
        if (GUILayout.Button("复制当前集合", EditorStyles.toolbarButton, GUILayout.Width(110f))) DuplicateSelectedCollection();
        if (GUILayout.Button("删除当前集合", EditorStyles.toolbarButton, GUILayout.Width(110f))) DeleteSelectedCollection();
        GUILayout.FlexibleSpace();
        GUILayout.Label("集合数量：" + collectionsProperty.arraySize, EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawCollectionList()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(230f));
        EditorGUILayout.LabelField("文章集合", EditorStyles.boldLabel);
        collectionScroll = EditorGUILayout.BeginScrollView(collectionScroll);
        for (int i = 0; i < collectionsProperty.arraySize; i++)
        {
            SerializedProperty collection = collectionsProperty.GetArrayElementAtIndex(i);
            string title = collection.FindPropertyRelative("title").stringValue;
            string id = collection.FindPropertyRelative("collectionId").stringValue;
            string label = string.IsNullOrWhiteSpace(title) ? (string.IsNullOrWhiteSpace(id) ? "未命名集合" : id) : title;
            GUIStyle style = i == selectedCollectionIndex ? EditorStyles.selectionRect : EditorStyles.label;
            if (GUILayout.Button(label, style)) selectedCollectionIndex = i;
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawCollectionDetails()
    {
        EditorGUILayout.BeginVertical();
        if (selectedCollectionIndex < 0 || selectedCollectionIndex >= collectionsProperty.arraySize)
        {
            EditorGUILayout.HelpBox("请选择左侧集合，或点击“新建文章集合”。", MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }

        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        SerializedProperty collection = GetSelectedCollection();
        EditorGUILayout.LabelField("集合信息", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("collectionId"), new GUIContent("Collection ID"));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("title"), new GUIContent("集合标题"));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("description"), new GUIContent("集合简介"), GUILayout.MinHeight(55f));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("coverSprite"), new GUIContent("集合封面图片"));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("category"), new GUIContent("分类"));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("tags"), new GUIContent("标签"), true);
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("difficulty"), new GUIContent("难度"));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("showInMenu"), new GUIContent("在 Menu 展示"));
        EditorGUILayout.PropertyField(collection.FindPropertyRelative("sortOrder"), new GUIContent("展示排序"));

        EditorGUILayout.Space(8f);
        DrawCurrentArticles(collection);
        EditorGUILayout.Space(8f);
        DrawAvailableArticles(collection);
        EditorGUILayout.Space(8f);
        DrawValidation(collection);
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawCurrentArticles(SerializedProperty collection)
    {
        SerializedProperty ids = collection.FindPropertyRelative("articleIds");
        EditorGUILayout.LabelField("当前集合文章（顺序即播放顺序）", EditorStyles.boldLabel);
        if (ids.arraySize == 0)
        {
            EditorGUILayout.HelpBox("当前集合还没有文章。请在下方点击“加入”。", MessageType.Warning);
            return;
        }

        for (int i = 0; i < ids.arraySize; i++)
        {
            string articleId = ids.GetArrayElementAtIndex(i).stringValue;
            string title = FindArticleTitle(articleId);
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField((i + 1) + ". " + (string.IsNullOrWhiteSpace(title) ? articleId : title));
            if (GUILayout.Button("↑", GUILayout.Width(28f)) && i > 0) SwapArticleIds(ids, i, i - 1);
            if (GUILayout.Button("↓", GUILayout.Width(28f)) && i < ids.arraySize - 1) SwapArticleIds(ids, i, i + 1);
            if (GUILayout.Button("移除", GUILayout.Width(45f))) { ids.DeleteArrayElementAtIndex(i); break; }
            EditorGUILayout.EndHorizontal();
        }
    }

    private void DrawAvailableArticles(SerializedProperty collection)
    {
        SerializedProperty ids = collection.FindPropertyRelative("articleIds");
        EditorGUILayout.LabelField("可加入文章", EditorStyles.boldLabel);
        articleFilter = EditorGUILayout.TextField("搜索文章", articleFilter);
        for (int i = 0; i < articlesProperty.arraySize; i++)
        {
            SerializedProperty article = articlesProperty.GetArrayElementAtIndex(i);
            string id = article.FindPropertyRelative("articleId").stringValue;
            string title = article.FindPropertyRelative("title").stringValue;
            if (string.IsNullOrWhiteSpace(id) || ContainsArticleId(ids, id)) continue;
            if (!string.IsNullOrWhiteSpace(articleFilter) &&
                !Contains(id, articleFilter) && !Contains(title, articleFilter)) continue;

            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.LabelField(string.IsNullOrWhiteSpace(title) ? id : title);
            if (GUILayout.Button("加入", GUILayout.Width(45f)))
            {
                ids.arraySize++;
                ids.GetArrayElementAtIndex(ids.arraySize - 1).stringValue = id;
            }
            EditorGUILayout.EndHorizontal();
        }
    }

    private void DrawValidation(SerializedProperty collection)
    {
        List<string> errors = ValidateCollection(collection);
        if (errors.Count == 0)
        {
            EditorGUILayout.HelpBox("状态：有效。集合可以被 Menu 选择器读取。", MessageType.Info);
            return;
        }
        for (int i = 0; i < errors.Count; i++) EditorGUILayout.HelpBox(errors[i], MessageType.Error);
    }

    private List<string> ValidateCollection(SerializedProperty collection)
    {
        List<string> errors = new List<string>();
        string id = collection.FindPropertyRelative("collectionId").stringValue;
        string title = collection.FindPropertyRelative("title").stringValue;
        if (string.IsNullOrWhiteSpace(id)) errors.Add("Collection ID 不能为空。");
        if (string.IsNullOrWhiteSpace(title)) errors.Add("集合标题不能为空。");
        if (!string.IsNullOrWhiteSpace(id) && HasDuplicateCollectionId(id)) errors.Add("Collection ID 重复：" + id);
        SerializedProperty ids = collection.FindPropertyRelative("articleIds");
        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < ids.arraySize; i++)
        {
            string articleId = ids.GetArrayElementAtIndex(i).stringValue;
            if (string.IsNullOrWhiteSpace(articleId)) { errors.Add("第 " + (i + 1) + " 个文章 ID 为空。"); continue; }
            if (!seen.Add(articleId)) errors.Add("文章 ID 重复：" + articleId);
            if (!ArticleExists(articleId)) errors.Add("文章 ID 不存在于 ArticleCatalog.articles：" + articleId);
        }
        return errors;
    }

    private bool HasDuplicateCollectionId(string collectionId)
    {
        int count = 0;
        for (int i = 0; i < collectionsProperty.arraySize; i++)
        {
            string candidate = collectionsProperty.GetArrayElementAtIndex(i).FindPropertyRelative("collectionId").stringValue;
            if (string.Equals(candidate, collectionId, System.StringComparison.OrdinalIgnoreCase)) count++;
        }
        return count > 1;
    }

    private void DuplicateSelectedCollection()
    {
        if (selectedCollectionIndex < 0 || selectedCollectionIndex >= collectionsProperty.arraySize) return;
        collectionsProperty.InsertArrayElementAtIndex(selectedCollectionIndex);
        selectedCollectionIndex++;
        SerializedProperty copy = GetSelectedCollection();
        copy.FindPropertyRelative("collectionId").stringValue += "_copy";
        copy.FindPropertyRelative("title").stringValue += " 副本";
    }

    private void DeleteSelectedCollection()
    {
        if (selectedCollectionIndex < 0 || selectedCollectionIndex >= collectionsProperty.arraySize) return;
        if (!EditorUtility.DisplayDialog("删除文章集合", "确定删除当前文章集合记录吗？不会删除集合中的单篇文章。", "删除", "取消")) return;
        collectionsProperty.DeleteArrayElementAtIndex(selectedCollectionIndex);
        selectedCollectionIndex = Mathf.Clamp(selectedCollectionIndex, -1, collectionsProperty.arraySize - 1);
    }

    private SerializedProperty GetSelectedCollection()
    {
        return collectionsProperty.GetArrayElementAtIndex(selectedCollectionIndex);
    }

    private bool ArticleExists(string articleId)
    {
        for (int i = 0; i < articlesProperty.arraySize; i++)
            if (articlesProperty.GetArrayElementAtIndex(i).FindPropertyRelative("articleId").stringValue == articleId) return true;
        return false;
    }

    private string FindArticleTitle(string articleId)
    {
        for (int i = 0; i < articlesProperty.arraySize; i++)
        {
            SerializedProperty article = articlesProperty.GetArrayElementAtIndex(i);
            if (article.FindPropertyRelative("articleId").stringValue == articleId)
                return article.FindPropertyRelative("title").stringValue;
        }
        return string.Empty;
    }

    private static bool ContainsArticleId(SerializedProperty ids, string articleId)
    {
        for (int i = 0; i < ids.arraySize; i++)
            if (ids.GetArrayElementAtIndex(i).stringValue == articleId) return true;
        return false;
    }

    private static void SwapArticleIds(SerializedProperty ids, int first, int second)
    {
        string value = ids.GetArrayElementAtIndex(first).stringValue;
        ids.GetArrayElementAtIndex(first).stringValue = ids.GetArrayElementAtIndex(second).stringValue;
        ids.GetArrayElementAtIndex(second).stringValue = value;
    }

    private static bool Contains(string value, string query)
    {
        return !string.IsNullOrEmpty(value) && value.IndexOf(query, System.StringComparison.OrdinalIgnoreCase) >= 0;
    }
}
#endif
