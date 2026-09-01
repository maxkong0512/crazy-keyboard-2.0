#if UNITY_EDITOR
using System.IO;
using UnityEditor;
using UnityEngine;
using TMPro;

public sealed class ArticleLayoutBuilderWindow : EditorWindow
{
    private ArticleData article;
    private ArticleStyleCatalog styleCatalog;
    private int selectedStyleIndex;
    private ArticleLayoutAssetData previewData;
    private Vector2 scroll;

    private TMP_FontAsset font;
    private int fontSize = 48;
    private ArticleTextFlowDirection flowDirection = ArticleTextFlowDirection.LeftToRight;
    private TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft;
    private float lineSpacing = 1f;
    private float columnSpacing = 1f;
    private float rowSpacing = 1f;
    private float safeMargin = 8f;
    private Color normalTextColor = Color.white;
    private Color verifiedTextColor = Color.green;
    private int rowsPerColumn = 12;
    private int charactersPerRow = 18;
    private float cellWidth = 48f;
    private float cellHeight = 58f;

    private ArticleStyleDefinition SelectedCatalogStyle
    {
        get
        {
            if (styleCatalog == null) return null;
            if (selectedStyleIndex <= 0) return styleCatalog.DefaultStyle;
            int index = selectedStyleIndex - 1;
            return index >= 0 && index < styleCatalog.Styles.Count ? styleCatalog.Styles[index] : null;
        }
    }

    [MenuItem("CK 2.0/Article Layout Builder")]
    public static void Open()
    {
        GetWindow<ArticleLayoutBuilderWindow>("Article Layout Builder");
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("文章固定排版构建器", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("在这里统一设置单篇文章的字体、字号、方向、颜色和固定排版参数。生成后可直接写入 ArticleStyleCatalog。", MessageType.Info);

        EditorGUI.BeginChangeCheck();
        article = (ArticleData)EditorGUILayout.ObjectField("Article Data", article, typeof(ArticleData), false);
        styleCatalog = (ArticleStyleCatalog)EditorGUILayout.ObjectField("Article Style Catalog", styleCatalog, typeof(ArticleStyleCatalog), false);
        if (EditorGUI.EndChangeCheck())
        {
            selectedStyleIndex = 0;
            LoadCatalogDefaults();
            previewData = null;
        }

        DrawStyleSelector();
        DrawArticleStyleFields();
        DrawFixedLayoutFields();
        DrawActions();

        if (previewData == null)
        {
            EditorGUILayout.HelpBox("请先选择 ArticleData，然后点击 Refresh Preview。", MessageType.Warning);
            return;
        }

        EditorGUILayout.LabelField("固定排版基准尺寸", previewData.baseWidth + " x " + previewData.baseHeight);
        scroll = EditorGUILayout.BeginScrollView(scroll, GUILayout.ExpandHeight(true));
        DrawPreview();
        EditorGUILayout.EndScrollView();
    }

    private void DrawStyleSelector()
    {
        if (styleCatalog == null) return;
        string[] names = new string[styleCatalog.Styles.Count + 1];
        names[0] = "Catalog Default";
        for (int i = 0; i < styleCatalog.Styles.Count; i++)
        {
            ArticleStyleDefinition item = styleCatalog.Styles[i];
            names[i + 1] = item == null || string.IsNullOrWhiteSpace(item.articleId) ? "<unnamed>" : item.articleId;
        }

        int next = EditorGUILayout.Popup("参考样式", Mathf.Clamp(selectedStyleIndex, 0, names.Length - 1), names);
        if (next != selectedStyleIndex)
        {
            selectedStyleIndex = next;
            LoadCatalogDefaults();
            previewData = null;
        }
    }

    private void LoadCatalogDefaults()
    {
        ArticleStyleDefinition source = SelectedCatalogStyle;
        if (source == null) return;
        font = source.font;
        fontSize = Mathf.Max(1, source.fontSize);
        flowDirection = source.flowDirection;
        alignment = source.alignment;
        lineSpacing = source.lineSpacing;
        columnSpacing = source.columnSpacing;
        rowSpacing = source.rowSpacing;
        safeMargin = source.safeMargin;
        normalTextColor = source.normalTextColor;
        verifiedTextColor = source.verifiedTextColor;
        if (source.baseRowsPerColumn > 0) rowsPerColumn = source.baseRowsPerColumn;
        if (source.baseCharactersPerRow > 0) charactersPerRow = source.baseCharactersPerRow;
    }

    private void DrawArticleStyleFields()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("文章样式", EditorStyles.boldLabel);
        font = (TMP_FontAsset)EditorGUILayout.ObjectField("Font", font, typeof(TMP_FontAsset), false);
        fontSize = Mathf.Max(1, EditorGUILayout.IntField("Font Size", fontSize));
        flowDirection = (ArticleTextFlowDirection)EditorGUILayout.EnumPopup("Flow Direction", flowDirection);
        alignment = (TextAlignmentOptions)EditorGUILayout.EnumPopup("Alignment", alignment);
        lineSpacing = Mathf.Max(0f, EditorGUILayout.FloatField("Line Spacing", lineSpacing));
        normalTextColor = EditorGUILayout.ColorField("Normal Text Color", normalTextColor);
        verifiedTextColor = EditorGUILayout.ColorField("Verified Text Color", verifiedTextColor);
    }

    private void DrawFixedLayoutFields()
    {
        EditorGUILayout.Space(6);
        EditorGUILayout.LabelField("固定排版参数", EditorStyles.boldLabel);
        columnSpacing = Mathf.Max(0f, EditorGUILayout.FloatField("Column Spacing", columnSpacing));
        rowSpacing = Mathf.Max(0f, EditorGUILayout.FloatField("Row Spacing", rowSpacing));
        safeMargin = Mathf.Max(0f, EditorGUILayout.FloatField("Safe Margin", safeMargin));
        rowsPerColumn = Mathf.Max(1, EditorGUILayout.IntField("Base Rows Per Column", rowsPerColumn));
        charactersPerRow = Mathf.Max(1, EditorGUILayout.IntField("Base Characters Per Row", charactersPerRow));
        cellWidth = Mathf.Max(1f, EditorGUILayout.FloatField("Base Cell Width", cellWidth));
        cellHeight = Mathf.Max(1f, EditorGUILayout.FloatField("Base Cell Height", cellHeight));
    }

    private void DrawActions()
    {
        EditorGUILayout.Space(6);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("Refresh Preview")) RefreshPreview();
            using (new EditorGUI.DisabledScope(previewData == null || article == null || styleCatalog == null))
            {
                if (GUILayout.Button("Build Layout And Add To Catalog")) BuildLayoutAndAddToCatalog();
            }
        }
    }

    private void RefreshPreview()
    {
        if (article == null)
        {
            ShowNotification(new GUIContent("请先选择 ArticleData。"));
            return;
        }

        ArticleStyleSnapshot snapshot = new ArticleStyleSnapshot
        {
            articleId = article.ArticleId,
            font = font,
            fontSize = fontSize,
            flowDirection = flowDirection,
            alignment = alignment,
            lineSpacing = lineSpacing,
            columnSpacing = columnSpacing,
            rowSpacing = rowSpacing,
            safeMargin = safeMargin,
            normalTextColor = normalTextColor,
            verifiedTextColor = verifiedTextColor,
            baseRowsPerColumn = rowsPerColumn,
            baseCharactersPerRow = charactersPerRow
        };
        previewData = ArticleLayoutEngine.Build(article.ArticleId, article.OriginalText ?? string.Empty, snapshot, cellWidth, cellHeight);
        Repaint();
    }

    private void DrawPreview()
    {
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

    private void BuildLayoutAndAddToCatalog()
    {
        if (previewData == null) RefreshPreview();
        if (previewData == null || styleCatalog == null || article == null) return;

        ArticleLayoutAsset layoutAsset = CreateLayoutAsset(previewData);
        if (layoutAsset == null) return;

        Undo.RecordObject(styleCatalog, "Add Article Layout Style");
        ArticleStyleDefinition target = FindOrCreateStyle(article.ArticleId);
        target.articleId = article.ArticleId;
        target.layoutAsset = layoutAsset;
        target.font = font;
        target.fontSize = fontSize;
        target.flowDirection = flowDirection;
        target.alignment = alignment;
        target.lineSpacing = lineSpacing;
        target.columnSpacing = columnSpacing;
        target.rowSpacing = rowSpacing;
        target.safeMargin = safeMargin;
        target.baseRowsPerColumn = rowsPerColumn;
        target.baseCharactersPerRow = charactersPerRow;
        target.normalTextColor = normalTextColor;
        target.verifiedTextColor = verifiedTextColor;
        EditorUtility.SetDirty(styleCatalog);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Selection.activeObject = styleCatalog;
        ShowNotification(new GUIContent("固定排版已生成并添加到 ArticleStyleCatalog。"));
    }

    private ArticleStyleDefinition FindOrCreateStyle(string articleId)
    {
        for (int i = 0; i < styleCatalog.Styles.Count; i++)
        {
            ArticleStyleDefinition item = styleCatalog.Styles[i];
            if (item != null && string.Equals(item.articleId, articleId, System.StringComparison.Ordinal)) return item;
        }
        ArticleStyleDefinition created = new ArticleStyleDefinition { articleId = articleId };
        styleCatalog.EditableStyles.Add(created);
        return created;
    }

    private static ArticleLayoutAsset CreateLayoutAsset(ArticleLayoutAssetData data)
    {
        string root = "Assets/Data/ArticleStyles";
        string generated = root + "/Generated";
        EnsureFolder(root, "Assets/Data", "ArticleStyles");
        EnsureFolder(generated, root, "Generated");
        string safeId = string.IsNullOrWhiteSpace(data.articleId) ? "article" : data.articleId.Replace("/", "_");
        string path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(generated, safeId + "_Layout.asset").Replace("\\", "/"));
        ArticleLayoutAsset asset = CreateInstance<ArticleLayoutAsset>();
        asset.articleId = data.articleId;
        asset.flowDirection = data.flowDirection;
        asset.baseWidth = data.baseWidth;
        asset.baseHeight = data.baseHeight;
        asset.baseFontSize = data.baseFontSize;
        for (int i = 0; i < data.characters.Count; i++)
        {
            ArticleLayoutCharacterData source = data.characters[i];
            asset.characters.Add(new ArticleLayoutCharacter
            {
                articleIndex = source.articleIndex,
                position = source.position,
                size = source.size,
                order = source.order
            });
        }
        AssetDatabase.CreateAsset(asset, path);
        return asset;
    }

    private static void EnsureFolder(string folder, string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
