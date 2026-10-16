#if UNITY_EDITOR
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class ArticleCollectionConfiguratorWindow : EditorWindow
{
    private const string CollectionFolder = "Assets/Data/Articles/Collections";
    private ArticleCatalog articleCatalog;
    private SerializedObject catalogObject;
    private SerializedProperty articlesProperty;
    private SerializedProperty collectionAssetsProperty;
    private SerializedObject selectedAssetObject;
    private ArticleCollectionAsset selectedAsset;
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
        EnsureCatalogObject();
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
            new GUIContent("ArticleCatalog.asset", "单篇文章目录和文章集合 Asset 索引"),
            articleCatalog,
            typeof(ArticleCatalog),
            false);
        if (EditorGUI.EndChangeCheck())
        {
            catalogObject = null;
            selectedAssetObject = null;
            selectedAsset = null;
            selectedCollectionIndex = -1;
        }
        if (articleCatalog == null)
        {
            EditorGUILayout.HelpBox("请将 Assets/Data/Articles/ArticleCatalog.asset 拖到这里。", MessageType.Info);
        }
    }

    private void EnsureCatalogObject()
    {
        if (catalogObject != null && catalogObject.targetObject == articleCatalog) return;
        catalogObject = new SerializedObject(articleCatalog);
        articlesProperty = catalogObject.FindProperty("articles");
        collectionAssetsProperty = catalogObject.FindProperty("collectionAssets");
        if (collectionAssetsProperty == null)
        {
            EditorGUILayout.HelpBox("ArticleCatalog 仍是旧版本脚本，请等待 Unity 编译完成后重试。", MessageType.Error);
        }
    }

    private void DrawToolbar()
    {
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (GUILayout.Button("新建文章集合 Asset", EditorStyles.toolbarButton, GUILayout.Width(145f))) CreateCollectionAsset();
        if (GUILayout.Button("复制当前集合", EditorStyles.toolbarButton, GUILayout.Width(110f))) DuplicateSelectedCollection();
        if (GUILayout.Button("删除当前集合", EditorStyles.toolbarButton, GUILayout.Width(110f))) DeleteSelectedCollection();
        GUILayout.FlexibleSpace();
        GUILayout.Label("集合索引数量：" + (collectionAssetsProperty == null ? 0 : collectionAssetsProperty.arraySize), EditorStyles.miniLabel);
        EditorGUILayout.EndHorizontal();
    }

    private void DrawCollectionList()
    {
        EditorGUILayout.BeginVertical(GUILayout.Width(250f));
        EditorGUILayout.LabelField("ArticleCollection*.asset", EditorStyles.boldLabel);
        collectionScroll = EditorGUILayout.BeginScrollView(collectionScroll);
        if (collectionAssetsProperty != null)
        {
            for (int i = 0; i < collectionAssetsProperty.arraySize; i++)
            {
                ArticleCollectionAsset asset = collectionAssetsProperty.GetArrayElementAtIndex(i).objectReferenceValue as ArticleCollectionAsset;
                string label = asset == null ? "缺失的集合 Asset" : (string.IsNullOrWhiteSpace(asset.title) ? asset.name : asset.title);
                GUIStyle style = i == selectedCollectionIndex ? EditorStyles.selectionRect : EditorStyles.label;
                if (GUILayout.Button(label, style)) SelectCollection(i);
            }
        }
        EditorGUILayout.EndScrollView();
        EditorGUILayout.EndVertical();
    }

    private void DrawCollectionDetails()
    {
        EditorGUILayout.BeginVertical();
        if (selectedAsset == null || selectedAssetObject == null)
        {
            EditorGUILayout.HelpBox("请点击“新建文章集合 Asset”，或选择左侧已有集合。", MessageType.Info);
            EditorGUILayout.EndVertical();
            return;
        }

        selectedAssetObject.Update();
        detailScroll = EditorGUILayout.BeginScrollView(detailScroll);
        EditorGUILayout.LabelField("集合 Asset 信息", EditorStyles.boldLabel);
        EditorGUILayout.LabelField("资源路径", AssetDatabase.GetAssetPath(selectedAsset), EditorStyles.miniLabel);
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("collectionId"), new GUIContent("Collection ID"));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("title"), new GUIContent("集合标题"));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("description"), new GUIContent("集合简介"), GUILayout.MinHeight(55f));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("coverSprite"), new GUIContent("集合封面图片"));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("category"), new GUIContent("分类"));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("tags"), new GUIContent("标签"), true);
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("difficulty"), new GUIContent("难度"));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("showInMenu"), new GUIContent("在 Menu 展示"));
        EditorGUILayout.PropertyField(selectedAssetObject.FindProperty("sortOrder"), new GUIContent("展示排序"));
        EditorGUILayout.Space(8f);
        DrawCurrentArticles();
        EditorGUILayout.Space(8f);
        DrawAvailableArticles();
        EditorGUILayout.Space(8f);
        DrawValidation();
        EditorGUILayout.EndScrollView();

        if (selectedAssetObject.ApplyModifiedProperties())
        {
            EditorUtility.SetDirty(selectedAsset);
            AssetDatabase.SaveAssets();
        }
        EditorGUILayout.EndVertical();
    }

    private void DrawCurrentArticles()
    {
        SerializedProperty ids = selectedAssetObject.FindProperty("articleIds");
        EditorGUILayout.LabelField("当前集合文章（顺序即播放顺序）", EditorStyles.boldLabel);
        if (ids.arraySize == 0)
        {
            EditorGUILayout.HelpBox("当前集合还没有文章，请在下方点击“加入”。", MessageType.Warning);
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

    private void DrawAvailableArticles()
    {
        SerializedProperty ids = selectedAssetObject.FindProperty("articleIds");
        EditorGUILayout.LabelField("可加入文章", EditorStyles.boldLabel);
        articleFilter = EditorGUILayout.TextField("搜索文章", articleFilter);
        for (int i = 0; i < articlesProperty.arraySize; i++)
        {
            SerializedProperty article = articlesProperty.GetArrayElementAtIndex(i);
            string id = article.FindPropertyRelative("articleId").stringValue;
            string title = article.FindPropertyRelative("title").stringValue;
            if (string.IsNullOrWhiteSpace(id) || ContainsArticleId(ids, id)) continue;
            if (!string.IsNullOrWhiteSpace(articleFilter) && !Contains(id, articleFilter) && !Contains(title, articleFilter)) continue;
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

    private void DrawValidation()
    {
        List<string> errors = ValidateSelectedAsset();
        if (errors.Count == 0)
        {
            EditorGUILayout.HelpBox("状态：有效。集合 Asset 已挂接到 ArticleCatalog 索引。", MessageType.Info);
            return;
        }
        for (int i = 0; i < errors.Count; i++) EditorGUILayout.HelpBox(errors[i], MessageType.Error);
    }

    private List<string> ValidateSelectedAsset()
    {
        List<string> errors = new List<string>();
        if (selectedAsset == null) return errors;
        if (string.IsNullOrWhiteSpace(selectedAsset.collectionId)) errors.Add("Collection ID 不能为空。");
        if (string.IsNullOrWhiteSpace(selectedAsset.title)) errors.Add("集合标题不能为空。");
        if (HasDuplicateCollectionId(selectedAsset.collectionId)) errors.Add("ArticleCatalog 索引中 Collection ID 重复：" + selectedAsset.collectionId);
        HashSet<string> seen = new HashSet<string>();
        for (int i = 0; i < selectedAsset.articleIds.Count; i++)
        {
            string articleId = selectedAsset.articleIds[i];
            if (string.IsNullOrWhiteSpace(articleId)) { errors.Add("第 " + (i + 1) + " 个文章 ID 为空。"); continue; }
            if (!seen.Add(articleId)) errors.Add("文章 ID 重复：" + articleId);
            if (!ArticleExists(articleId)) errors.Add("文章 ID 不存在于 ArticleCatalog.articles：" + articleId);
        }
        return errors;
    }

    private void CreateCollectionAsset()
    {
        EnsureCollectionFolder();
        ArticleCollectionAsset asset = CreateInstance<ArticleCollectionAsset>();
        asset.collectionId = "collection_" + System.Guid.NewGuid().ToString("N").Substring(0, 8);
        asset.title = "新文章集合";
        string path = AssetDatabase.GenerateUniqueAssetPath(CollectionFolder + "/ArticleCollection.asset");
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        catalogObject.Update();
        collectionAssetsProperty.arraySize++;
        collectionAssetsProperty.GetArrayElementAtIndex(collectionAssetsProperty.arraySize - 1).objectReferenceValue = asset;
        catalogObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(articleCatalog);
        AssetDatabase.SaveAssets();
        SelectCollection(collectionAssetsProperty.arraySize - 1);
    }

    private void DuplicateSelectedCollection()
    {
        if (selectedAsset == null) return;
        EnsureCollectionFolder();
        ArticleCollectionAsset copy = Instantiate(selectedAsset);
        copy.collectionId += "_copy";
        copy.title += " 副本";
        string path = AssetDatabase.GenerateUniqueAssetPath(CollectionFolder + "/" + copy.name + "_Copy.asset");
        AssetDatabase.CreateAsset(copy, path);
        AssetDatabase.SaveAssets();
        catalogObject.Update();
        collectionAssetsProperty.arraySize++;
        collectionAssetsProperty.GetArrayElementAtIndex(collectionAssetsProperty.arraySize - 1).objectReferenceValue = copy;
        catalogObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(articleCatalog);
        AssetDatabase.SaveAssets();
        SelectCollection(collectionAssetsProperty.arraySize - 1);
    }

    private void DeleteSelectedCollection()
    {
        if (selectedAsset == null || selectedCollectionIndex < 0) return;
        if (!EditorUtility.DisplayDialog("删除文章集合 Asset", "确定删除当前集合 Asset 及其 ArticleCatalog 索引吗？集合中的单篇文章不会被删除。", "删除", "取消")) return;
        string path = AssetDatabase.GetAssetPath(selectedAsset);
        catalogObject.Update();
        collectionAssetsProperty.DeleteArrayElementAtIndex(selectedCollectionIndex);
        catalogObject.ApplyModifiedProperties();
        EditorUtility.SetDirty(articleCatalog);
        AssetDatabase.SaveAssets();
        if (!string.IsNullOrWhiteSpace(path)) AssetDatabase.DeleteAsset(path);
        selectedAsset = null;
        selectedAssetObject = null;
        selectedCollectionIndex = -1;
        AssetDatabase.SaveAssets();
    }

    private void SelectCollection(int index)
    {
        selectedCollectionIndex = index;
        if (collectionAssetsProperty == null || index < 0 || index >= collectionAssetsProperty.arraySize)
        {
            selectedAsset = null;
            selectedAssetObject = null;
            return;
        }
        selectedAsset = collectionAssetsProperty.GetArrayElementAtIndex(index).objectReferenceValue as ArticleCollectionAsset;
        selectedAssetObject = selectedAsset == null ? null : new SerializedObject(selectedAsset);
    }

    private void EnsureCollectionFolder()
    {
        if (AssetDatabase.IsValidFolder("Assets/Data/Articles/Collections")) return;
        if (!AssetDatabase.IsValidFolder("Assets/Data/Articles")) AssetDatabase.CreateFolder("Assets/Data", "Articles");
        AssetDatabase.CreateFolder("Assets/Data/Articles", "Collections");
    }

    private bool HasDuplicateCollectionId(string id)
    {
        if (string.IsNullOrWhiteSpace(id) || collectionAssetsProperty == null) return false;
        int count = 0;
        for (int i = 0; i < collectionAssetsProperty.arraySize; i++)
        {
            ArticleCollectionAsset asset = collectionAssetsProperty.GetArrayElementAtIndex(i).objectReferenceValue as ArticleCollectionAsset;
            if (asset != null && string.Equals(asset.collectionId, id, System.StringComparison.OrdinalIgnoreCase)) count++;
        }
        return count > 1;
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
            if (article.FindPropertyRelative("articleId").stringValue == articleId) return article.FindPropertyRelative("title").stringValue;
        }
        return string.Empty;
    }

    private static bool ContainsArticleId(SerializedProperty ids, string articleId)
    {
        for (int i = 0; i < ids.arraySize; i++) if (ids.GetArrayElementAtIndex(i).stringValue == articleId) return true;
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
