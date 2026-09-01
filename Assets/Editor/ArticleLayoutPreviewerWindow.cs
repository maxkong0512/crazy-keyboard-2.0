#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;

public sealed class ArticleLayoutPreviewerWindow : EditorWindow
{
    private ArticleData article;
    private ArticleStyleCatalog styleCatalog;
    private ArticleStyleDefinition style;
    private int rowsPerColumn = 12;
    private int charactersPerRow = 18;
    private float cellWidth = 48f;
    private float cellHeight = 58f;
    private Vector2 scroll;
    private ArticleLayoutAssetData previewData;

    [MenuItem("CK 2.0/Article Layout Previewer")]
    public static void Open()
    {
        GetWindow<ArticleLayoutPreviewerWindow>("Article Layout Previewer");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("固定文章排版预览器", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("本工具只在编辑器中预览和生成固定布局，不修改正式场景。生成的布局以基准坐标保存，运行时由 ArticleDisplaySession 整体缩放。", MessageType.Info);

        article = (ArticleData)EditorGUILayout.ObjectField("Article Data", article, typeof(ArticleData), false);
        styleCatalog = (ArticleStyleCatalog)EditorGUILayout.ObjectField("Article Style Catalog", styleCatalog, typeof(ArticleStyleCatalog), false);

        if (styleCatalog != null)
        {
            string[] names = new string[styleCatalog.Styles.Count + 1];
            names[0] = "Catalog Default";
            for (int i = 0; i < styleCatalog.Styles.Count; i++)
            {
                ArticleStyleDefinition item = styleCatalog.Styles[i];
                names[i + 1] = item == null || string.IsNullOrEmpty(item.articleId) ? "<unnamed>" : item.articleId;
            }
            int selected = style == null ? 0 : FindStyleIndex(styleCatalog, style) + 1;
            int next = EditorGUILayout.Popup("Style", Mathf.Clamp(selected, 0, names.Length - 1), names);
            style = next == 0 ? styleCatalog.DefaultStyle : styleCatalog.Styles[next - 1];
        }

        if (style != null)
        {
            EditorGUILayout.LabelField("Flow Direction", style.flowDirection.ToString());
            EditorGUILayout.ObjectField("Font", style.font, typeof(TMPro.TMP_FontAsset), false);
            EditorGUILayout.LabelField("Font Size", style.fontSize.ToString());
        }

        rowsPerColumn = Mathf.Max(1, EditorGUILayout.IntField("Rows Per Column", rowsPerColumn));
        charactersPerRow = Mathf.Max(1, EditorGUILayout.IntField("Characters Per Row", charactersPerRow));
        cellWidth = Mathf.Max(1f, EditorGUILayout.FloatField("Base Cell Width", cellWidth));
        cellHeight = Mathf.Max(1f, EditorGUILayout.FloatField("Base Cell Height", cellHeight));

        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Refresh Preview")) RefreshPreview();
            using (new EditorGUI.DisabledScope(previewData == null))
            {
                if (GUILayout.Button("Save Fixed Layout Asset")) SaveLayoutAsset();
            }
        }

        if (previewData == null)
        {
            EditorGUILayout.HelpBox("请选择 ArticleData，然后点击 Refresh Preview。", MessageType.Warning);
            return;
        }

        EditorGUILayout.LabelField("Base Size", previewData.baseWidth + " x " + previewData.baseHeight);
        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
        DrawPreview();
        EditorGUILayout.EndScrollView();
    }

    private void RefreshPreview()
    {
        if (article == null) return;
        ArticleStyleSnapshot snapshot = new ArticleStyleSnapshot(style);
        snapshot.baseRowsPerColumn = rowsPerColumn;
        snapshot.baseCharactersPerRow = charactersPerRow;
        previewData = ArticleLayoutEngine.Build(article.ArticleId, article.OriginalText, snapshot, cellWidth, cellHeight);
        Repaint();
    }

    private void DrawPreview()
    {
        if (previewData == null) return;
        string text = article == null ? string.Empty : article.OriginalText ?? string.Empty;
        int count = Mathf.Min(text.Length, previewData.characters.Count);
        for (int i = 0; i < count; i++)
        {
            ArticleLayoutCharacterData item = previewData.characters[i];
            Rect rect = new Rect(item.position.x, -item.position.y, item.size.x, item.size.y);
            GUI.Label(rect, text[item.articleIndex].ToString());
        }
        GUILayout.Space(Mathf.Max(40f, previewData.baseHeight));
    }

    private void SaveLayoutAsset()
    {
        string directory = "Assets/Data/ArticleStyles/Generated";
        if (!AssetDatabase.IsValidFolder("Assets/Data/ArticleStyles")) AssetDatabase.CreateFolder("Assets/Data", "ArticleStyles");
        if (!AssetDatabase.IsValidFolder(directory)) AssetDatabase.CreateFolder("Assets/Data/ArticleStyles", "Generated");

        string safeId = string.IsNullOrEmpty(previewData.articleId) ? "article" : previewData.articleId.Replace("/", "_");
        string path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(directory, safeId + "_Layout.asset").Replace("\\", "/"));
        ArticleLayoutAsset asset = CreateInstance<ArticleLayoutAsset>();
        asset.articleId = previewData.articleId;
        asset.flowDirection = previewData.flowDirection;
        asset.baseWidth = previewData.baseWidth;
        asset.baseHeight = previewData.baseHeight;
        asset.baseFontSize = previewData.baseFontSize;
        for (int i = 0; i < previewData.characters.Count; i++)
        {
            ArticleLayoutCharacterData source = previewData.characters[i];
            asset.characters.Add(new ArticleLayoutCharacter
            {
                articleIndex = source.articleIndex,
                position = source.position,
                size = source.size,
                order = source.order
            });
        }
        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = asset;
        EditorGUIUtility.PingObject(asset);
    }

    private static int FindStyleIndex(ArticleStyleCatalog catalog, ArticleStyleDefinition target)
    {
        for (int i = 0; i < catalog.Styles.Count; i++)
        {
            if (ReferenceEquals(catalog.Styles[i], target)) return i;
        }
        return -1;
    }
}
#endif
