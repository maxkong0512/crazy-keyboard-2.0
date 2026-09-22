#if UNITY_EDITOR
using System.IO;
using System.Collections.Generic;
using System.Text;
using UnityEditor;
using UnityEngine;
using TMPro;

public sealed class ArticleLayoutBuilderWindow : EditorWindow
{
    private enum PreviewBackground
    {
        White,
        Black
    }

    private ArticleData article;
    private ArticleStyleCatalog styleCatalog;
    private ArticleLayoutAsset existingLayoutAsset;
    private RectTransform horizontalView;
    private RectTransform verticalView;
    private int selectedStyleIndex;
    private ArticleLayoutAssetData previewData;
    private Vector2 previewScroll;
    private Vector2 leftPanelScroll;
    private Vector2 lineBreakScroll;
    private const float PreviewWindowWidth = 900f;
    private const float PreviewWindowHeight = 420f;
    private const float PreviewScrollbarThickness = 16f;
    private const string EditorPrefsPrefix = "CrazyKeyboard.ArticleLayoutBuilder.";
    private const string StyleCatalogPrefsKey = EditorPrefsPrefix + "StyleCatalogGuid";
    private const string HorizontalViewPrefsKey = EditorPrefsPrefix + "HorizontalViewGlobalId";
    private const string VerticalViewPrefsKey = EditorPrefsPrefix + "VerticalViewGlobalId";
    private const string FontPrefsKey = EditorPrefsPrefix + "FontGuid";
    private string layoutText = string.Empty;
    private string layoutTextSnapshot = string.Empty;
    private bool hasLayoutTextSnapshot;
    private bool lineBreakEditorActive;
    private bool undoLayoutTextRequested;
    private bool skipTextAreaSyncOnce;
    private bool layoutTextInitialized;

    private TMP_FontAsset font;
    private int fontSize = 48;
    private ArticleTextFlowDirection flowDirection = ArticleTextFlowDirection.LeftToRight;
    private TextAlignmentOptions alignment = TextAlignmentOptions.TopLeft;
    private float lineSpacing = 1f;
    private float characterSpacing = 0f;
    private float columnSpacing = 1f;
    private float rowSpacing = 1f;
    private float safeMargin = 8f;
    private Color normalTextColor = Color.white;
    private Color verifiedTextColor = Color.green;

    // 右侧预览只使用已保存的 Game 数据，不直接读取正在编辑的临时参数。
    private TMP_FontAsset savedPreviewFont;
    private int savedPreviewFontSize = 48;
    private ArticleTextFlowDirection savedPreviewFlowDirection = ArticleTextFlowDirection.LeftToRight;
    private TextAlignmentOptions savedPreviewAlignment = TextAlignmentOptions.TopLeft;
    private float savedPreviewSafeMargin = 8f;
    private Color savedPreviewNormalTextColor = Color.white;
    private Color savedPreviewVerifiedTextColor = Color.green;
    private int rowsPerColumn = 12;
    private int charactersPerRow = 18;
    private float cellWidth = 48f;
    private float cellHeight = 58f;
    // Game 正文背景为白色；Builder 预览默认保持同样的背景。
    private PreviewBackground previewBackground = PreviewBackground.White;
    private bool articleStyleFoldout;
    private bool fixedLayoutFoldout = true;
    private bool lineBreakFoldout;
    private bool missingGlyphFoldout;
    private bool spacingOverrideFoldout;
    private List<ArticleLayoutSpacingOverride> spacingOverrides = new List<ArticleLayoutSpacingOverride>();
    private int lineBreakCursorArticleIndex = -1;
    private int lineBreakCursorTextPosition = -1;
    private string lineBreakCursorDescription = "请将光标放入逐行换行编辑器。";
    private float spacingInsertAmount = 16f;
    private int spacingInsertCount = 1;
    private float lineBreakSpacingStep = 16f;
    private bool missingGlyphReportReady;
    private string missingMainFontText = string.Empty;
    private string missingFallbackText = string.Empty;
    private string missingFinalText = string.Empty;
    private string missingHexSequence = string.Empty;

    private GameObject tmpPreviewRoot;
    private Canvas tmpPreviewCanvas;
    private Camera tmpPreviewCamera;
    private RenderTexture tmpPreviewTexture;
    private int tmpPreviewRevision;
    private int tmpPreviewRenderedRevision = -1;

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

    private void OnEnable()
    {
        RestoreEditorPreferences();
    }

    private void OnDisable()
    {
        SaveEditorPreferences();
        DestroyTmpPreview();
    }

    private void RestoreEditorPreferences()
    {
        styleCatalog = LoadAssetFromGuid<ArticleStyleCatalog>(EditorPrefs.GetString(StyleCatalogPrefsKey, string.Empty));
        font = LoadAssetFromGuid<TMP_FontAsset>(EditorPrefs.GetString(FontPrefsKey, string.Empty));
        horizontalView = LoadSceneObject<RectTransform>(EditorPrefs.GetString(HorizontalViewPrefsKey, string.Empty));
        verticalView = LoadSceneObject<RectTransform>(EditorPrefs.GetString(VerticalViewPrefsKey, string.Empty));
    }

    private void SaveEditorPreferences()
    {
        EditorPrefs.SetString(StyleCatalogPrefsKey, GetAssetGuid(styleCatalog));
        EditorPrefs.SetString(FontPrefsKey, GetAssetGuid(font));
        EditorPrefs.SetString(HorizontalViewPrefsKey, GetGlobalObjectId(horizontalView));
        EditorPrefs.SetString(VerticalViewPrefsKey, GetGlobalObjectId(verticalView));
    }

    private static string GetAssetGuid(UnityEngine.Object asset)
    {
        if (asset == null) return string.Empty;
        string path = AssetDatabase.GetAssetPath(asset);
        return string.IsNullOrEmpty(path) ? string.Empty : AssetDatabase.AssetPathToGUID(path);
    }

    private static T LoadAssetFromGuid<T>(string guid) where T : UnityEngine.Object
    {
        if (string.IsNullOrEmpty(guid)) return null;
        string path = AssetDatabase.GUIDToAssetPath(guid);
        return string.IsNullOrEmpty(path) ? null : AssetDatabase.LoadAssetAtPath<T>(path);
    }

    private static string GetGlobalObjectId(UnityEngine.Object target)
    {
        return target == null ? string.Empty : GlobalObjectId.GetGlobalObjectIdSlow(target).ToString();
    }

    private static T LoadSceneObject<T>(string globalObjectId) where T : UnityEngine.Object
    {
        if (string.IsNullOrEmpty(globalObjectId)) return null;
        GlobalObjectId id;
        if (!GlobalObjectId.TryParse(globalObjectId, out id)) return null;
        return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as T;
    }

    private void OnGUI()
    {
        InterceptLineBreakUndoBeforeUnityHandlesIt();
        EditorGUILayout.LabelField("文章固定排版构建器", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("在这里统一设置单篇文章的字体、字号、方向、颜色和固定排版参数。生成后可直接写入 ArticleStyleCatalog。", MessageType.Info);

        using (new EditorGUILayout.HorizontalScope())
        {
            using (var leftScrollScope = new EditorGUILayout.ScrollViewScope(leftPanelScroll, GUILayout.Width(560f)))
            {
                leftPanelScroll = leftScrollScope.scrollPosition;
                EditorGUI.BeginChangeCheck();
                bool existingLayoutChanged = false;
                article = (ArticleData)EditorGUILayout.ObjectField("Article Data", article, typeof(ArticleData), false);
                styleCatalog = (ArticleStyleCatalog)EditorGUILayout.ObjectField("Article Style Catalog", styleCatalog, typeof(ArticleStyleCatalog), false);
                ArticleLayoutAsset previousLayoutAsset = existingLayoutAsset;
                existingLayoutAsset = (ArticleLayoutAsset)EditorGUILayout.ObjectField("Existing Layout Asset", existingLayoutAsset, typeof(ArticleLayoutAsset), false);
                existingLayoutChanged = existingLayoutAsset != previousLayoutAsset;
                horizontalView = (RectTransform)EditorGUILayout.ObjectField("Horizontal View", horizontalView, typeof(RectTransform), true);
                verticalView = (RectTransform)EditorGUILayout.ObjectField("Vertical View", verticalView, typeof(RectTransform), true);
                if (EditorGUI.EndChangeCheck())
                {
                    SaveEditorPreferences();
                    selectedStyleIndex = FindStyleIndexForArticle(article);
                    LoadCatalogDefaults();
            layoutText = article == null ? string.Empty : article.OriginalText ?? string.Empty;
            layoutTextSnapshot = string.Empty;
            hasLayoutTextSnapshot = false;
            lineBreakEditorActive = false;
            undoLayoutTextRequested = false;
            skipTextAreaSyncOnce = false;
            layoutTextInitialized = article != null;
            spacingOverrides.Clear();
            previewData = null;
                    if (existingLayoutChanged && existingLayoutAsset != null)
                    {
                        TryAutoLoadArticleDataForLayout(existingLayoutAsset);
                    }
                }

                DrawStyleSelector();
                previewBackground = (PreviewBackground)EditorGUILayout.EnumPopup("Preview Background", previewBackground);
                DrawArticleStyleFields();
                DrawFixedLayoutFields();
                DrawSpacingOverrides();
                DrawLineBreakEditor();
                DrawMissingGlyphChecker();
                DrawActions();
            }

            EditorGUILayout.Space(10f);
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(PreviewWindowWidth + PreviewScrollbarThickness + 8f)))
            {
                if (previewData == null)
                {
                    EditorGUILayout.HelpBox("请先选择 ArticleData，或拖入 Existing Layout Asset 后点击 Load Existing Layout。", MessageType.Warning);
                }
                else
                {
                    DrawPreviewViewport();
                }
            }
        }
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

    private int FindStyleIndexForArticle(ArticleData targetArticle)
    {
        if (styleCatalog == null || targetArticle == null || string.IsNullOrWhiteSpace(targetArticle.ArticleId))
            return 0;

        for (int i = 0; i < styleCatalog.Styles.Count; i++)
        {
            ArticleStyleDefinition item = styleCatalog.Styles[i];
            if (item != null && string.Equals(item.articleId, targetArticle.ArticleId, System.StringComparison.Ordinal))
                return i + 1;
        }

        return 0;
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
        characterSpacing = Mathf.Max(0f, source.characterSpacing);
        columnSpacing = source.columnSpacing;
        rowSpacing = source.rowSpacing;
        safeMargin = source.safeMargin;
        normalTextColor = source.normalTextColor;
        verifiedTextColor = source.verifiedTextColor;
        // 行列数量是派生值，不从 Catalog 作为独立输入加载。
        ApplyViewportCellSize();
    }

    private void DrawArticleStyleFields()
    {
        EditorGUILayout.Space(6);
        articleStyleFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(articleStyleFoldout, "文章样式");
        if (articleStyleFoldout)
        {
            EditorGUI.BeginChangeCheck();
            int previousFontSize = fontSize;
            font = (TMP_FontAsset)EditorGUILayout.ObjectField("正文字体", font, typeof(TMP_FontAsset), false);
            // 使用实时提交的 IntField，避免点击保存按钮时 DelayedIntField 仍保留旧值。
            fontSize = EditorGUILayout.IntField("字体大小", fontSize);
            fontSize = Mathf.Max(1, fontSize);
            flowDirection = (ArticleTextFlowDirection)EditorGUILayout.EnumPopup("阅读方向", flowDirection);
            alignment = (TextAlignmentOptions)EditorGUILayout.EnumPopup("字符对齐方式", alignment);
            lineSpacing = Mathf.Max(0f, EditorGUILayout.FloatField("行列间距", lineSpacing));
            characterSpacing = Mathf.Max(0f, EditorGUILayout.FloatField("字符间距", characterSpacing));
            normalTextColor = EditorGUILayout.ColorField("待打文字颜色", normalTextColor);
            verifiedTextColor = EditorGUILayout.ColorField("已验证文字颜色", verifiedTextColor);
            if (EditorGUI.EndChangeCheck())
            {
                SaveEditorPreferences();
                // 字号是唯一的布局主参数；修改字号、字体、方向或间距后，自动布局需要重新计算。
                if (fontSize != previousFontSize)
                {
                    CaptureSavedPreviewStyle();
                    tmpPreviewRevision++;
                }
                previewData = null;
                InvalidateMissingGlyphReport();
                Repaint();
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawFixedLayoutFields()
    {
        EditorGUILayout.Space(6);
        fixedLayoutFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(fixedLayoutFoldout, "固定排版参数");
        if (fixedLayoutFoldout)
        {
            EditorGUI.BeginChangeCheck();
            safeMargin = Mathf.Max(0f, EditorGUILayout.FloatField("安全边距", safeMargin));
            if (EditorGUI.EndChangeCheck())
            {
                SaveEditorPreferences();
                previewData = null;
                InvalidateMissingGlyphReport();
                Repaint();
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void InterceptLineBreakUndoBeforeUnityHandlesIt()
    {
        if (!lineBreakEditorActive || !hasLayoutTextSnapshot) return;

        Event current = Event.current;
        bool hasLayoutUndoModifiers = current.alt && (current.control || current.command);
        bool isKeyDownUndo = current.type == EventType.KeyDown &&
                              current.keyCode == KeyCode.Z &&
                              hasLayoutUndoModifiers;
        bool isMacCommandUndo = Application.platform == RuntimePlatform.OSXEditor &&
                                (current.type == EventType.ValidateCommand ||
                                 current.type == EventType.ExecuteCommand) &&
                                current.commandName == "Undo";
        if (!isKeyDownUndo && !isMacCommandUndo) return;

        // Consume the event before Unity's scene-level Undo system can handle it.
        undoLayoutTextRequested = true;
        current.Use();
    }

    private void DrawSpacingOverrides()
    {
        EditorGUILayout.Space(6);
        spacingOverrideFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(spacingOverrideFoldout, "字符间距覆盖");
        if (spacingOverrideFoldout)
        {
            EditorGUILayout.HelpBox("不修改正文内容，只在指定 articleIndex 之后增加额外距离。全局字符间距仍由上方样式参数控制。LeftToRight 调整后续列的横向位置，TopToBottom 调整后续行的纵向位置。", MessageType.None);
            UpdateLineBreakCursorState();
            EditorGUILayout.LabelField("当前光标位置", lineBreakCursorDescription);
            using (new EditorGUILayout.HorizontalScope())
            {
                spacingInsertAmount = Mathf.Max(0f, EditorGUILayout.FloatField("插入间距", spacingInsertAmount));
                spacingInsertCount = Mathf.Clamp(EditorGUILayout.IntField("连续位置数", spacingInsertCount), 1, 999);
                using (new EditorGUI.DisabledScope(lineBreakCursorArticleIndex < 0))
                {
                    if (GUILayout.Button("在光标处插入", GUILayout.Width(120f)))
                    {
                        InsertSpacingOverridesAtCursor(spacingInsertAmount, spacingInsertCount);
                    }
                }
            }
            for (int i = 0; i < spacingOverrides.Count; i++)
            {
                ArticleLayoutSpacingOverride item = spacingOverrides[i];
                if (item == null)
                {
                    item = new ArticleLayoutSpacingOverride();
                    spacingOverrides[i] = item;
                }

                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUI.BeginChangeCheck();
                    item.afterArticleIndex = Mathf.Max(0, EditorGUILayout.IntField("字符之后", item.afterArticleIndex));
                    item.extraSpacing = Mathf.Max(0f, EditorGUILayout.FloatField("额外间距", item.extraSpacing));
                    bool changed = EditorGUI.EndChangeCheck();
                    if (GUILayout.Button("删除", GUILayout.Width(48f)))
                    {
                        spacingOverrides.RemoveAt(i);
                        i--;
                        changed = true;
                    }
                    if (changed)
                    {
                        previewData = null;
                        InvalidateMissingGlyphReport();
                        Repaint();
                    }
                }
            }

            if (GUILayout.Button("增加字符间距覆盖"))
            {
                spacingOverrides.Add(new ArticleLayoutSpacingOverride
                {
                    afterArticleIndex = 0,
                    extraSpacing = 16f
                });
                previewData = null;
                Repaint();
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void UpdateLineBreakCursorState()
    {
        if (string.IsNullOrEmpty(layoutText))
        {
            lineBreakCursorArticleIndex = -1;
            lineBreakCursorTextPosition = 0;
            lineBreakCursorDescription = "正文为空，无法插入字符间距。";
            return;
        }

                if (GUIUtility.keyboardControl == 0)
            return;
        TextEditor editor = GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor;
        if (editor == null) return;

        int cursor = Mathf.Clamp(editor.cursorIndex, 0, layoutText.Length);
        if (cursor == lineBreakCursorTextPosition && lineBreakCursorArticleIndex >= -1) return;

        int articleCountBefore = 0;
        int previousTextPosition = -1;
        for (int i = 0; i < cursor; i++)
        {
            if (layoutText[i] == '\r' || layoutText[i] == '\n') continue;
            previousTextPosition = i;
            articleCountBefore++;
        }

        lineBreakCursorTextPosition = cursor;
        lineBreakCursorArticleIndex = articleCountBefore - 1;
        if (lineBreakCursorArticleIndex < 0)
        {
            lineBreakCursorDescription = "当前光标位于正文开始之前，不对应任何字符之后的位置。";
        }
        else
        {
            char previous = layoutText[previousTextPosition];
            string next = "正文结束";
            for (int i = cursor; i < layoutText.Length; i++)
            {
                if (layoutText[i] != '\r' && layoutText[i] != '\n')
                {
                    next = layoutText[i].ToString();
                    break;
                }
            }
            lineBreakCursorDescription = string.Format("第 {0} 个字符之后（articleIndex: {1}）：{2}｜{3}", articleCountBefore, lineBreakCursorArticleIndex, previous, next);
        }
        Repaint();
    }

    private void InsertSpacingOverridesAtCursor(float amount, int count)
    {
        if (lineBreakCursorArticleIndex < 0) return;
        int startIndex = lineBreakCursorArticleIndex;
        for (int i = 0; i < Mathf.Max(1, count); i++)
        {
            int targetIndex = startIndex + i;
            ArticleLayoutSpacingOverride existing = null;
            for (int j = 0; j < spacingOverrides.Count; j++)
            {
                if (spacingOverrides[j] != null && spacingOverrides[j].afterArticleIndex == targetIndex)
                {
                    existing = spacingOverrides[j];
                    break;
                }
            }

            if (existing == null)
            {
                spacingOverrides.Add(new ArticleLayoutSpacingOverride
                {
                    afterArticleIndex = targetIndex,
                    extraSpacing = amount
                });
            }
                    else
        {
            existing.extraSpacing += amount;
        }

        }

        previewData = null;
        tmpPreviewRevision++;
        Repaint();
    }

    private void DrawLineBreakEditor()
    {
        if (article == null) return;
        if (!layoutTextInitialized)
        {
            layoutText = article.OriginalText ?? string.Empty;
            layoutTextInitialized = true;
        }

        EditorGUILayout.Space(6);
        lineBreakFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(lineBreakFoldout, "逐行换行编辑");
        if (lineBreakFoldout)
        {
            // The foldout is the editing context. Keep it active across IMGUI event passes
            // so the first Ctrl+Alt+Z is handled before Unity's global command routing.
            lineBreakEditorActive = true;
            EditorGUILayout.HelpBox("在文本中按 Enter 插入强制换行。LeftToRight 模式下，文字从上到下，到达 Horizontal View 高度后向右换列；TopToBottom 模式下，文字从左到右，到达 Vertical View 宽度后向下换行。不要删除或增加文章字符。\n撤销快捷键：Ctrl + Alt + Z（macOS：Command + Option + Z）。普通 Ctrl + Z 保留给 Unity 全局撤销。", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("Reset From Article Data", GUILayout.Width(180f)))
                {
            layoutText = article.OriginalText ?? string.Empty;
            layoutTextSnapshot = string.Empty;
            hasLayoutTextSnapshot = false;
            lineBreakEditorActive = false;
            undoLayoutTextRequested = false;
            skipTextAreaSyncOnce = false;
            layoutTextInitialized = true;
            previewData = null;
                        GUI.FocusControl(null);
                }
                using (new EditorGUI.DisabledScope(!hasLayoutTextSnapshot))
                {
                    if (GUILayout.Button("撤销当前更改", GUILayout.Width(180f)))
                    {
                        // Restore immediately, then skip this frame's stale TextArea return value.
                        layoutText = layoutTextSnapshot;
                        layoutTextSnapshot = string.Empty;
                        hasLayoutTextSnapshot = false;
                        undoLayoutTextRequested = false;
                        skipTextAreaSyncOnce = true;
                        previewData = null;
                        GUI.changed = true;
                        GUI.FocusControl(null);
                        Repaint();
                    }
                }
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                lineBreakSpacingStep = Mathf.Max(0f, EditorGUILayout.FloatField("固定间距单位", lineBreakSpacingStep));
                using (new EditorGUI.DisabledScope(lineBreakCursorArticleIndex < 0))
                {
                    if (GUILayout.Button("增加间距", GUILayout.Width(120f)))
                    {
                        InsertSpacingOverridesAtCursor(lineBreakSpacingStep, 1);
                    }
                }
                EditorGUILayout.LabelField("重复点击会累加当前字符之后的间距。", GUILayout.MinWidth(220f));
            }

            GUIStyle editorStyle = new GUIStyle(EditorStyles.textArea)
            {
                wordWrap = true
            };
            const float editorViewportHeight = 300f;
            float editorContentWidth = 520f;
            float estimatedContentHeight = editorStyle.CalcHeight(new GUIContent(layoutText ?? string.Empty), editorContentWidth);
            float editorContentHeight = Mathf.Max(editorViewportHeight + 1f, estimatedContentHeight + 12f);
            using (var editorScrollScope = new EditorGUILayout.ScrollViewScope(
                lineBreakScroll,
                false,
                true,
                GUILayout.Height(editorViewportHeight)))
            {
                lineBreakScroll = editorScrollScope.scrollPosition;
                GUI.SetNextControlName("ArticleLayoutBuilderLineBreakTextArea");
                                string edited = EditorGUILayout.TextArea(
                    layoutText,
                    editorStyle,
                    GUILayout.Width(editorContentWidth),
                    GUILayout.Height(editorContentHeight));
                if (skipTextAreaSyncOnce)
                {
                    skipTextAreaSyncOnce = false;
                }
                else if (undoLayoutTextRequested)
                {
                    layoutText = layoutTextSnapshot;
                    hasLayoutTextSnapshot = false;
                    undoLayoutTextRequested = false;
                    previewData = null;
                    InvalidateMissingGlyphReport();
                    GUI.changed = true;
                    Repaint();
                }
                else if (hasLayoutTextSnapshot &&
                         string.Equals(edited, layoutTextSnapshot, System.StringComparison.Ordinal))
                {
                    // Unity's TextArea may process Ctrl+Z internally before returning its value.
                    // Treat the returned previous text as an already completed undo, not as a new edit.
                    layoutText = edited;
                    hasLayoutTextSnapshot = false;
                    previewData = null;
                    InvalidateMissingGlyphReport();
                    GUI.changed = true;
                }
                else if (!string.Equals(edited, layoutText, System.StringComparison.Ordinal))
                {
                    layoutTextSnapshot = layoutText;
                    hasLayoutTextSnapshot = true;
                    lineBreakEditorActive = true;
                    layoutText = edited;
                    previewData = null;
                    InvalidateMissingGlyphReport();
                }
                UpdateLineBreakCursorState();
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void DrawMissingGlyphChecker()
    {
        EditorGUILayout.Space(6);
        missingGlyphFoldout = EditorGUILayout.BeginFoldoutHeaderGroup(missingGlyphFoldout, "当前文章缺字检查");
        if (missingGlyphFoldout)
        {
            EditorGUILayout.HelpBox("扫描当前文章的唯一字符，区分主字体缺失、fallback 已补齐和最终仍缺失的字符。", MessageType.None);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(article == null || font == null))
                {
                    if (GUILayout.Button("检查当前文章缺字", GUILayout.Width(180f)))
                    {
                        CheckCurrentArticleMissingGlyphs();
                    }
                }
                using (new EditorGUI.DisabledScope(!missingGlyphReportReady))
                {
                    if (GUILayout.Button("复制最终缺字编码", GUILayout.Width(180f)))
                    {
                        EditorGUIUtility.systemCopyBuffer = missingHexSequence;
                        ShowNotification(new GUIContent("已复制最终缺字的 Unicode 十六进制编码。"));
                    }
                }
            }

            if (!missingGlyphReportReady)
            {
                EditorGUILayout.HelpBox("请点击“检查当前文章缺字”。", MessageType.Info);
            }
            else
            {
                EditorGUILayout.LabelField("主字体缺失字符", string.IsNullOrEmpty(missingMainFontText) ? "无" : missingMainFontText);
                EditorGUILayout.LabelField("Fallback 已补齐", string.IsNullOrEmpty(missingFallbackText) ? "无" : missingFallbackText);
                EditorGUILayout.LabelField("最终仍缺失字符", string.IsNullOrEmpty(missingFinalText) ? "无" : missingFinalText);
                EditorGUILayout.LabelField("Character Sequence (Hex)");
                EditorGUILayout.SelectableLabel(string.IsNullOrEmpty(missingHexSequence) ? "（无）" : missingHexSequence, EditorStyles.textField, GUILayout.Height(18f));
            }
        }
        EditorGUILayout.EndFoldoutHeaderGroup();
    }

    private void CheckCurrentArticleMissingGlyphs()
    {
        missingMainFontText = string.Empty;
        missingFallbackText = string.Empty;
        missingFinalText = string.Empty;
        missingHexSequence = string.Empty;
        missingGlyphReportReady = true;
        if (article == null || font == null) return;

        string text = string.IsNullOrEmpty(layoutText) ? (article.OriginalText ?? string.Empty) : layoutText;
        var seen = new HashSet<int>();
        var mainMissing = new StringBuilder();
        var fallbackCovered = new StringBuilder();
        var finalMissing = new StringBuilder();
        var hex = new List<string>();

        for (int i = 0; i < text.Length; i++)
        {
            int codePoint = char.ConvertToUtf32(text, i);
            if (codePoint > 0xFFFF) i++;
            if (codePoint == '\r' || codePoint == '\n' || codePoint == '\t' || !seen.Add(codePoint)) continue;

            string glyph = char.ConvertFromUtf32(codePoint);
            bool inMainFont = FontAssetContainsCharacter(font, codePoint, false, new HashSet<TMP_FontAsset>());
            bool inFallbackChain = !inMainFont && FontAssetContainsCharacter(font, codePoint, true, new HashSet<TMP_FontAsset>());
            if (inMainFont) continue;

            string label = glyph + " (U+" + codePoint.ToString("X4") + ")";
            mainMissing.Append(label).Append(" ");
            if (inFallbackChain)
            {
                fallbackCovered.Append(label).Append(" ");
            }
            else
            {
                finalMissing.Append(label).Append(" ");
                hex.Add(codePoint.ToString("X4"));
            }
        }

        missingMainFontText = mainMissing.ToString().TrimEnd();
        missingFallbackText = fallbackCovered.ToString().TrimEnd();
        missingFinalText = finalMissing.ToString().TrimEnd();
        missingHexSequence = string.Join(",", hex);
        Repaint();
    }

    private static bool FontAssetContainsCharacter(TMP_FontAsset asset, int codePoint, bool includeFallbacks, HashSet<TMP_FontAsset> visited)
    {
        if (asset == null || !visited.Add(asset)) return false;
        if (asset.characterLookupTable != null && asset.characterLookupTable.ContainsKey((uint)codePoint)) return true;
        if (!includeFallbacks || asset.fallbackFontAssetTable == null) return false;
        for (int i = 0; i < asset.fallbackFontAssetTable.Count; i++)
        {
            if (FontAssetContainsCharacter(asset.fallbackFontAssetTable[i], codePoint, true, visited)) return true;
        }
        return false;
    }

    private void InvalidateMissingGlyphReport()
    {
        missingGlyphReportReady = false;
        missingMainFontText = string.Empty;
        missingFallbackText = string.Empty;
        missingFinalText = string.Empty;
        missingHexSequence = string.Empty;
    }

    private void DrawActions()
    {
        EditorGUILayout.Space(6);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(existingLayoutAsset == null))
            {
                if (GUILayout.Button("加载已有 Layout"))
                {
                    if (article == null) TryAutoLoadArticleDataForLayout(existingLayoutAsset);
                    else LoadExistingLayout();
                }
            }
            using (new EditorGUI.DisabledScope(existingLayoutAsset == null || article == null))
            {
                if (GUILayout.Button("保存到当前 Layout")) SaveChangesToExistingLayout();
            }
        }
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUI.DisabledScope(existingLayoutAsset == null || article == null))
            {
                if (GUILayout.Button("保存并预览 Game 效果")) SaveChangesAndPreviewGameLayout();
            }
            // 新文章首次载入时 previewData 尚未生成，但 BuildLayoutAndAddToCatalog()
            // 会先调用 RefreshPreview()。因此这里不能把 previewData 作为按钮启用条件。
            using (new EditorGUI.DisabledScope(article == null || styleCatalog == null))
            {
                if (GUILayout.Button("生成新 Layout 并加入目录")) BuildLayoutAndAddToCatalog();
            }
        }
    }

    private void TryAutoLoadArticleDataForLayout(ArticleLayoutAsset layoutAsset)
    {
        if (layoutAsset == null || string.IsNullOrWhiteSpace(layoutAsset.articleId)) return;

        string[] guids = AssetDatabase.FindAssets("t:ArticleData");
        for (int i = 0; i < guids.Length; i++)
        {
            string path = AssetDatabase.GUIDToAssetPath(guids[i]);
            ArticleData candidate = AssetDatabase.LoadAssetAtPath<ArticleData>(path);
            if (candidate != null && string.Equals(candidate.ArticleId, layoutAsset.articleId, System.StringComparison.Ordinal))
            {
                article = candidate;
                LoadExistingLayout();
                return;
            }
        }

        ShowNotification(new GUIContent("未找到 Article ID 对应的 ArticleData：" + layoutAsset.articleId));
    }

    private void LoadExistingLayout()
    {
        if (existingLayoutAsset == null || article == null) return;
        if (!string.Equals(existingLayoutAsset.articleId, article.ArticleId, System.StringComparison.Ordinal))
        {
            ShowNotification(new GUIContent("Existing Layout 的 Article ID 与当前 Article Data 不一致。"));
            return;
        }

        flowDirection = existingLayoutAsset.flowDirection;
        cellWidth = Mathf.Max(1f, existingLayoutAsset.characters.Count > 0 ? existingLayoutAsset.characters[0].size.x : cellWidth);
        cellHeight = Mathf.Max(1f, existingLayoutAsset.characters.Count > 0 ? existingLayoutAsset.characters[0].size.y : cellHeight);
        previewData = CopyLayoutAssetToData(existingLayoutAsset);
        spacingOverrides = CloneSpacingOverrides(existingLayoutAsset.spacingOverrides);
        layoutText = BuildBreakTextFromLayout(existingLayoutAsset, article.OriginalText ?? string.Empty);
        layoutTextSnapshot = string.Empty;
        hasLayoutTextSnapshot = false;
        lineBreakEditorActive = false;
        undoLayoutTextRequested = false;
        skipTextAreaSyncOnce = false;
        layoutTextInitialized = true;

        ArticleStyleDefinition source = FindStyleByArticleId(article.ArticleId);
        if (source == null)
        {
            previewData = null;
            ShowNotification(new GUIContent("未找到该文章对应的 Article Style Catalog 样式，已禁止混合加载 Layout 参数。"));
            return;
        }

        if (existingLayoutAsset.flowDirection != source.flowDirection)
        {
            previewData = null;
            ShowNotification(new GUIContent("Existing Layout 的阅读方向与 Article Style Catalog 不一致，请重新构建 Layout。"));
            return;
        }

        // Existing Layout 只提供固定几何数据；所有样式参数统一从 Catalog 读取。
        font = source.font;
        fontSize = Mathf.Max(1, source.fontSize);
        flowDirection = source.flowDirection;
        alignment = source.alignment;
        lineSpacing = source.lineSpacing;
        characterSpacing = Mathf.Max(0f, source.characterSpacing);
        safeMargin = source.safeMargin;
        normalTextColor = source.normalTextColor;
        verifiedTextColor = source.verifiedTextColor;
        // 行列数量不再从 Catalog 作为独立输入读取；它们由字号、字体度量、Viewport、边距和间距自动计算。
        ApplyViewportCellSize();

        CaptureSavedPreviewStyle();
        tmpPreviewRevision++;
        Repaint();
        ShowNotification(new GUIContent("已加载已有 Layout，可修改后覆盖保存。"));
    }

    private void SaveChangesToExistingLayout()
    {
        if (existingLayoutAsset == null || article == null) return;
        if (previewData == null)
        {
            RefreshPreview();
            if (previewData == null) return;
        }
        if (!string.Equals(existingLayoutAsset.articleId, article.ArticleId, System.StringComparison.Ordinal))
        {
            ShowNotification(new GUIContent("Existing Layout 的 Article ID 与当前 Article Data 不一致，已阻止覆盖保存。"));
            return;
        }

        string currentArticleId = article.ArticleId == null ? string.Empty : article.ArticleId.Trim();
        if (string.IsNullOrEmpty(currentArticleId) || string.IsNullOrEmpty(previewData.articleId))
        {
            ShowNotification(new GUIContent("已阻止使用空 Article ID 覆盖 Layout。"));
            return;
        }
        if (!string.Equals(previewData.articleId, currentArticleId, System.StringComparison.Ordinal))
        {
            ShowNotification(new GUIContent("Preview Data 的 Article ID 与当前文章不一致，已阻止覆盖 Layout。"));
            return;
        }
        existingLayoutAsset.articleId = currentArticleId;
        previewData.articleId = currentArticleId;
        existingLayoutAsset.font = font;
        existingLayoutAsset.flowDirection = previewData.flowDirection;
        existingLayoutAsset.baseWidth = previewData.baseWidth;
        existingLayoutAsset.baseHeight = previewData.baseHeight;
        // baseFontSize 必须使用当前 Builder 输入框的字号，而不能继续使用旧 previewData 元数据。
        existingLayoutAsset.baseFontSize = Mathf.Max(1, fontSize);
        previewData.baseFontSize = existingLayoutAsset.baseFontSize;
        existingLayoutAsset.spacingOverrides = CloneSpacingOverrides(spacingOverrides);
        existingLayoutAsset.characters.Clear();
        for (int i = 0; i < previewData.characters.Count; i++)
        {
            ArticleLayoutCharacterData source = previewData.characters[i];
            existingLayoutAsset.characters.Add(new ArticleLayoutCharacter
            {
                articleIndex = source.articleIndex,
                lineIndex = source.lineIndex,
                slotIndex = source.slotIndex,
                forceBreakAfter = source.forceBreakAfter,
                position = source.position,
                size = source.size,
                order = source.order
            });
        }

        EditorUtility.SetDirty(existingLayoutAsset);
        if (styleCatalog != null)
        {
            ArticleStyleDefinition target = FindStyleByArticleId(article.ArticleId);
            if (target != null)
            {
                target.font = font;
                target.fontSize = fontSize;
                target.flowDirection = flowDirection;
                target.alignment = alignment;
                target.lineSpacing = lineSpacing;
                target.characterSpacing = characterSpacing;
                target.safeMargin = safeMargin;
                target.baseRowsPerColumn = rowsPerColumn;
                target.baseCharactersPerRow = charactersPerRow;
                target.normalTextColor = normalTextColor;
                target.verifiedTextColor = verifiedTextColor;
                EditorUtility.SetDirty(styleCatalog);
            }
        }
        AssetDatabase.SaveAssets();
        EditorApplication.delayCall += () =>
        {
            if (existingLayoutAsset != null) Selection.activeObject = existingLayoutAsset;
        };
        ShowNotification(new GUIContent("已有 Layout 已覆盖保存，Catalog 引用保持不变。"));
    }

    private ArticleStyleDefinition FindStyleByArticleId(string articleId)
    {
        if (styleCatalog == null || string.IsNullOrWhiteSpace(articleId)) return null;
        for (int i = 0; i < styleCatalog.Styles.Count; i++)
        {
            ArticleStyleDefinition item = styleCatalog.Styles[i];
            if (item != null && string.Equals(item.articleId, articleId, System.StringComparison.Ordinal)) return item;
        }
        return null;
    }

    private static List<ArticleLayoutSpacingOverride> CloneSpacingOverrides(List<ArticleLayoutSpacingOverride> source)
    {
        List<ArticleLayoutSpacingOverride> result = new List<ArticleLayoutSpacingOverride>();
        if (source == null) return result;
        for (int i = 0; i < source.Count; i++)
        {
            ArticleLayoutSpacingOverride item = source[i];
            if (item == null) continue;
            result.Add(new ArticleLayoutSpacingOverride
            {
                afterArticleIndex = item.afterArticleIndex,
                extraSpacing = item.extraSpacing
            });
        }
        return result;
    }

    private static ArticleLayoutAssetData CopyLayoutAssetToData(ArticleLayoutAsset asset)
    {
        ArticleLayoutAssetData data = new ArticleLayoutAssetData
        {
            articleId = asset.articleId,
            flowDirection = asset.flowDirection,
            baseWidth = asset.baseWidth,
            baseHeight = asset.baseHeight,
            baseFontSize = asset.baseFontSize
        };
        for (int i = 0; i < asset.characters.Count; i++)
        {
            ArticleLayoutCharacter source = asset.characters[i];
            if (source == null) continue;
            data.characters.Add(new ArticleLayoutCharacterData
            {
                articleIndex = source.articleIndex,
                lineIndex = source.lineIndex,
                slotIndex = source.slotIndex,
                forceBreakAfter = source.forceBreakAfter,
                position = source.position,
                size = source.size,
                order = source.order
            });
        }
        data.spacingOverrides = CloneSpacingOverrides(asset.spacingOverrides);
        return data;
    }

    private static string BuildBreakTextFromLayout(ArticleLayoutAsset asset, string fallbackText)
    {
        if (asset == null || asset.characters == null || asset.characters.Count == 0) return fallbackText ?? string.Empty;
        List<ArticleLayoutCharacter> ordered = new List<ArticleLayoutCharacter>(asset.characters);
        ordered.Sort((a, b) => a.order.CompareTo(b.order));
        StringBuilder builder = new StringBuilder();
        for (int i = 0; i < ordered.Count; i++)
        {
            ArticleLayoutCharacter item = ordered[i];
            if (item == null || item.articleIndex < 0 || item.articleIndex >= (fallbackText ?? string.Empty).Length) continue;
            builder.Append(fallbackText[item.articleIndex]);
            if (item.forceBreakAfter && i < ordered.Count - 1) builder.Append('\n');
        }
        return builder.ToString();
    }

    private void RefreshPreview()
    {
        if (article == null)
        {
            ShowNotification(new GUIContent("请先选择 ArticleData。"));
            return;
        }

        ApplyViewportCellSize();
        ArticleStyleSnapshot snapshot = new ArticleStyleSnapshot
        {
            articleId = article.ArticleId,
            font = font,
            fontSize = fontSize,
            flowDirection = flowDirection,
            alignment = alignment,
            lineSpacing = lineSpacing,
            characterSpacing = characterSpacing,
            // 旧字段保留在样式资产中用于兼容，但 Builder 新布局统一只使用 Line Spacing。
            columnSpacing = 0f,
            rowSpacing = 0f,
            safeMargin = safeMargin,
            normalTextColor = normalTextColor,
            verifiedTextColor = verifiedTextColor,
            baseRowsPerColumn = rowsPerColumn,
            baseCharactersPerRow = charactersPerRow
        };
        string breakText = string.IsNullOrEmpty(layoutText) ? article.OriginalText ?? string.Empty : layoutText;
        previewData = BuildLayoutFromBreakText(article.ArticleId, breakText, snapshot, cellWidth, cellHeight);
        previewData.spacingOverrides = CloneSpacingOverrides(spacingOverrides);
        previewData.ApplySpacingOverrides();
        tmpPreviewRevision++;
        Repaint();
    }

    private void ApplyViewportCellSize()
    {
        Vector2 viewSize = GetSelectedViewSize();
        float usableWidth = Mathf.Max(1f, viewSize.x - safeMargin * 2f);
        float usableHeight = Mathf.Max(1f, viewSize.y - safeMargin * 2f);

        // 字号是唯一的布局主参数。字符格尺寸使用 TMP 字体的行高比例，避免把字号和行列数当成两套独立约束。
        float pointSize = font == null ? 0f : font.faceInfo.pointSize;
        float lineHeight = font == null ? 0f : font.faceInfo.lineHeight;
        float lineHeightScale = pointSize > 0.01f && lineHeight > 0.01f ? lineHeight / pointSize : 1f;
        cellHeight = Mathf.Max(1f, fontSize * lineHeightScale);
        cellWidth = Mathf.Max(1f, fontSize);

        float stepY = cellHeight + Mathf.Max(0f, characterSpacing);
        float stepX = cellWidth + Mathf.Max(0f, characterSpacing);
        rowsPerColumn = Mathf.Max(1, Mathf.FloorToInt((usableHeight + characterSpacing) / Mathf.Max(1f, stepY)));
        charactersPerRow = Mathf.Max(1, Mathf.FloorToInt((usableWidth + characterSpacing) / Mathf.Max(1f, stepX)));
    }

    private static ArticleLayoutAssetData BuildLayoutFromBreakText(string articleId, string source, ArticleStyleSnapshot style, float cellWidth, float cellHeight)
    {
        string original = source ?? string.Empty;
        string compact = original.Replace("\r", string.Empty).Replace("\n", string.Empty);
        ArticleLayoutAssetData automatic = ArticleLayoutEngine.Build(articleId, compact, style, cellWidth, cellHeight);
        if (original.IndexOf('\n') < 0) return automatic;

        List<string> lines = new List<string>(original.Replace("\r", string.Empty).Split('\n'));
        int characterCount = 0;
        for (int i = 0; i < lines.Count; i++) characterCount += lines[i].Length;
        if (characterCount != compact.Length) return automatic;

        float width = Mathf.Max(1f, cellWidth);
        float height = Mathf.Max(1f, cellHeight);
        ArticleTextFlowDirection direction = style == null ? ArticleTextFlowDirection.LeftToRight : style.flowDirection;
        float columnGap = style == null ? 0f : Mathf.Max(0f, direction == ArticleTextFlowDirection.LeftToRight ? style.lineSpacing : style.characterSpacing);
        float rowGap = style == null ? 0f : Mathf.Max(0f, direction == ArticleTextFlowDirection.TopToBottom ? style.lineSpacing : style.characterSpacing);
        float stepX = width + columnGap;
        float stepY = height + rowGap;
        ArticleLayoutAssetData result = new ArticleLayoutAssetData
        {
            articleId = articleId ?? string.Empty,
            flowDirection = direction,
            baseFontSize = style == null ? 48f : Mathf.Max(1f, style.fontSize)
        };
        int articleIndex = 0;
        int maxLine = 0;
        int maxSlot = 0;
        int line = 0;
        int slot = 0;
        int limit = direction == ArticleTextFlowDirection.LeftToRight
            ? (style == null ? 1 : Mathf.Max(1, style.baseRowsPerColumn))
            : (style == null ? 1 : Mathf.Max(1, style.baseCharactersPerRow));

        for (int sourceLine = 0; sourceLine < lines.Count; sourceLine++)
        {
            string inputLine = lines[sourceLine] ?? string.Empty;
            for (int i = 0; i < inputLine.Length; i++)
            {
                if (slot >= limit)
                {
                    line++;
                    slot = 0;
                }

                int lineIndex = direction == ArticleTextFlowDirection.LeftToRight ? slot : line;
                int slotIndex = direction == ArticleTextFlowDirection.LeftToRight ? line : slot;
                float x = direction == ArticleTextFlowDirection.LeftToRight ? line * stepX : slot * stepX;
                float y = direction == ArticleTextFlowDirection.LeftToRight ? -slot * stepY : -line * stepY;
                result.characters.Add(new ArticleLayoutCharacterData
                {
                    articleIndex = articleIndex++,
                    lineIndex = lineIndex,
                    slotIndex = slotIndex,
                    forceBreakAfter = i == inputLine.Length - 1,
                    order = articleIndex - 1,
                    position = new Vector2(x, y),
                    size = new Vector2(width, height)
                });
                maxLine = Mathf.Max(maxLine, lineIndex);
                maxSlot = Mathf.Max(maxSlot, slotIndex);
                slot++;
            }

            // 文本中的 Enter 是主动换列/换行；空行也保留为空白排版单位。
            if (sourceLine < lines.Count - 1)
            {
                line++;
                slot = 0;
            }
        }

        if (direction == ArticleTextFlowDirection.LeftToRight)
        {
            int columnCount = maxSlot + 1;
            int rowCount = Mathf.Max(limit, maxLine + 1);
            result.baseWidth = Mathf.Max(1f, columnCount * width + Mathf.Max(0, columnCount - 1) * columnGap);
            result.baseHeight = Mathf.Max(1f, rowCount * height + Mathf.Max(0, rowCount - 1) * rowGap);
        }
        else
        {
            int columnCount = Mathf.Max(limit, maxSlot + 1);
            int rowCount = maxLine + 1;
            result.baseWidth = Mathf.Max(1f, columnCount * width + Mathf.Max(0, columnCount - 1) * columnGap);
            result.baseHeight = Mathf.Max(1f, rowCount * height + Mathf.Max(0, rowCount - 1) * rowGap);
        }
        return result;
    }

    private void DrawPreviewViewport()
    {
        string text = article == null ? string.Empty : article.OriginalText ?? string.Empty;
        int count = Mathf.Min(text.Length, previewData.characters.Count);
        Vector2 gameViewportSize = GetSelectedViewSize();
        bool horizontalScroll = savedPreviewFlowDirection != ArticleTextFlowDirection.TopToBottom;
        float viewportWidth = PreviewWindowWidth;
        float viewportHeight = PreviewWindowHeight;
        float gameViewportWidth = Mathf.Max(1f, gameViewportSize.x);
        float gameViewportHeight = Mathf.Max(1f, gameViewportSize.y);

        // 与 ArticleDisplaySession 使用同一个 Game 缩放基准，再把结果缩放到编辑器窗口。
        float gameScale = horizontalScroll
            ? gameViewportHeight / Mathf.Max(1f, previewData.baseHeight)
            : gameViewportWidth / Mathf.Max(1f, previewData.baseWidth);
        gameScale = Mathf.Max(0.01f, gameScale);
        float margin = Mathf.Max(0f, savedPreviewSafeMargin) * gameScale;
        float gameContentWidth = Mathf.Max(gameViewportWidth, previewData.baseWidth * gameScale + margin * 2f);
        float gameContentHeight = Mathf.Max(gameViewportHeight, previewData.baseHeight * gameScale + margin * 2f);

        float previewVisibleWidth = Mathf.Max(1f, viewportWidth - (horizontalScroll ? 0f : PreviewScrollbarThickness) - 2f);
        float previewVisibleHeight = Mathf.Max(1f, viewportHeight - (horizontalScroll ? PreviewScrollbarThickness : 0f) - 2f);
        float displayScale = horizontalScroll
            ? previewVisibleHeight / gameViewportHeight
            : previewVisibleWidth / gameViewportWidth;
        displayScale = Mathf.Max(0.01f, displayScale);
        float contentWidth = gameContentWidth * displayScale;
        float contentHeight = gameContentHeight * displayScale;
        if (horizontalScroll) previewScroll.y = 0f;
        else previewScroll.x = 0f;

        EditorGUILayout.LabelField("预览窗口尺寸", FormatSize(new Vector2(viewportWidth, viewportHeight)));
        EditorGUILayout.LabelField("Game Viewport 尺寸", FormatSize(gameViewportSize));
        EditorGUILayout.LabelField("预览滚动方向", horizontalScroll ? "横向" : "纵向");
        Rect viewportRect = GUILayoutUtility.GetRect(viewportWidth, viewportHeight, GUILayout.ExpandWidth(false));
        Rect contentRect = new Rect(0f, 0f, contentWidth, contentHeight);
        if (horizontalScroll)
            previewScroll = GUI.BeginScrollView(viewportRect, previewScroll, contentRect, true, false);
        else
            previewScroll = GUI.BeginScrollView(viewportRect, previewScroll, contentRect, false, true);

        Color previewSolidColor = previewBackground == PreviewBackground.White ? Color.white : Color.black;
        // 先铺设不透明底板，避免 ScrollView 或 RenderTexture 透明区域透出 Unity 编辑器灰色背景。
        EditorGUI.DrawRect(contentRect, previewSolidColor);
        RenderTmpPreview(text, count, gameScale, margin, gameContentWidth, gameContentHeight);
        if (tmpPreviewTexture != null && tmpPreviewRenderedRevision == tmpPreviewRevision)
        {
            Rect textureRect = new Rect(0f, 0f, contentWidth, contentHeight);
            Color previousGuiColor = GUI.color;
            GUI.color = Color.white;
            GUI.DrawTexture(textureRect, tmpPreviewTexture, ScaleMode.StretchToFill, false);
            GUI.color = previousGuiColor;
            if (savedPreviewFont == null)
                EditorGUI.HelpBox(new Rect(8f, 8f, 360f, 24f), "预览字体未设置，当前仅显示背景。", MessageType.Warning);
        }
        else
        {
            EditorGUI.HelpBox(new Rect(8f, 8f, 360f, 24f), "TMP 预览正在初始化，请稍候。", MessageType.Info);
        }
        GUI.EndScrollView();
    }

    private void RenderTmpPreview(string text, int count, float previewScale, float margin, float contentWidth, float contentHeight)
    {
        if (previewData == null) return;
        // 窗口重载后 savedPreviewFont 可能尚未恢复；使用当前 Builder 字体补齐，避免在创建 RenderTexture 前提前返回。
        if (savedPreviewFont == null && font != null)
        {
            CaptureSavedPreviewStyle();
            tmpPreviewRevision++;
        }
        EnsureTmpPreviewObjects(contentWidth, contentHeight);
        if (tmpPreviewRenderedRevision == tmpPreviewRevision) return;

        for (int i = tmpPreviewRoot.transform.childCount - 1; i >= 0; i--)
            DestroyImmediate(tmpPreviewRoot.transform.GetChild(i).gameObject);

        Color previewSolidColor = previewBackground == PreviewBackground.White ? Color.white : Color.black;
        previewSolidColor.a = 1f;
        tmpPreviewCamera.backgroundColor = previewSolidColor;
        tmpPreviewCamera.orthographicSize = contentHeight * 0.5f;
        tmpPreviewCamera.aspect = Mathf.Max(0.01f, contentWidth / Mathf.Max(1f, contentHeight));
        tmpPreviewCamera.transform.position = new Vector3(contentWidth * 0.5f, contentHeight * 0.5f, -100f);

        if (savedPreviewFont != null)
        {
            for (int i = 0; i < count; i++)
            {
                ArticleLayoutCharacterData item = previewData.characters[i];
            if (item.articleIndex < 0 || item.articleIndex >= text.Length) continue;
            GameObject characterObject = new GameObject("TMPPreview_" + item.articleIndex);
            characterObject.hideFlags = HideFlags.HideAndDontSave;
            characterObject.layer = 31;
            characterObject.transform.SetParent(tmpPreviewCanvas.transform, false);
            RectTransform rect = characterObject.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.zero;
            rect.pivot = Vector2.zero;
            rect.sizeDelta = item.size * previewScale;
            rect.anchoredPosition = new Vector2(
                margin + item.position.x * previewScale,
                contentHeight - margin + item.position.y * previewScale - item.size.y * previewScale);
            TextMeshProUGUI characterView = characterObject.AddComponent<TextMeshProUGUI>();
            characterView.font = savedPreviewFont;
            characterView.fontSize = Mathf.Max(1f, savedPreviewFontSize * previewScale);
            characterView.text = text[item.articleIndex].ToString();
            characterView.color = savedPreviewNormalTextColor;
            characterView.alignment = savedPreviewAlignment;
            characterView.textWrappingMode = TextWrappingModes.NoWrap;
            characterView.overflowMode = TextOverflowModes.Overflow;
                characterView.richText = false;
            }
        }

        Canvas.ForceUpdateCanvases();
        tmpPreviewCamera.Render();
        tmpPreviewRenderedRevision = tmpPreviewRevision;
    }

    private void EnsureTmpPreviewObjects(float contentWidth, float contentHeight)
    {
        if (tmpPreviewRoot == null)
        {
            tmpPreviewRoot = new GameObject("ArticleLayoutBuilder_TMPPreview");
            tmpPreviewRoot.hideFlags = HideFlags.HideAndDontSave;
            tmpPreviewCanvas = tmpPreviewRoot.AddComponent<Canvas>();
            tmpPreviewCanvas.renderMode = RenderMode.ScreenSpaceCamera;
            tmpPreviewCanvas.gameObject.layer = 31;
            tmpPreviewCamera = new GameObject("ArticleLayoutBuilder_TMPPreviewCamera").AddComponent<Camera>();
            tmpPreviewCamera.gameObject.hideFlags = HideFlags.HideAndDontSave;
            tmpPreviewCamera.gameObject.layer = 31;
            tmpPreviewCamera.cullingMask = 1 << 31;
            tmpPreviewCamera.orthographic = true;
            tmpPreviewCamera.clearFlags = CameraClearFlags.SolidColor;
            tmpPreviewCamera.allowHDR = false;
            tmpPreviewCamera.allowMSAA = false;
            tmpPreviewCamera.useOcclusionCulling = false;
            tmpPreviewCanvas.worldCamera = tmpPreviewCamera;
        }

        int width = Mathf.Clamp(Mathf.CeilToInt(contentWidth), 64, 8192);
        int height = Mathf.Clamp(Mathf.CeilToInt(contentHeight), 64, 8192);
        if (tmpPreviewTexture == null || tmpPreviewTexture.width != width || tmpPreviewTexture.height != height)
        {
            if (tmpPreviewTexture != null)
            {
                tmpPreviewCamera.targetTexture = null;
                tmpPreviewTexture.Release();
            }
            tmpPreviewTexture = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                name = "ArticleLayoutBuilder_TMPPreviewTexture",
                hideFlags = HideFlags.HideAndDontSave,
                useMipMap = false,
                autoGenerateMips = false
            };
            tmpPreviewTexture.Create();
            tmpPreviewCamera.targetTexture = tmpPreviewTexture;
            tmpPreviewRenderedRevision = -1;
        }
        tmpPreviewCanvas.GetComponent<RectTransform>().sizeDelta = new Vector2(contentWidth, contentHeight);
    }

    private void DestroyTmpPreview()
    {
        // 必须先解除 Camera 对 RenderTexture 的绑定，再释放或销毁 RenderTexture。
        if (tmpPreviewCamera != null)
        {
            tmpPreviewCamera.targetTexture = null;
        }
        if (tmpPreviewTexture != null)
        {
            tmpPreviewTexture.Release();
            DestroyImmediate(tmpPreviewTexture);
            tmpPreviewTexture = null;
        }
        if (tmpPreviewRoot != null) DestroyImmediate(tmpPreviewRoot);
        if (tmpPreviewCamera != null) DestroyImmediate(tmpPreviewCamera.gameObject);
        tmpPreviewRoot = null;
        tmpPreviewCanvas = null;
        tmpPreviewCamera = null;
        tmpPreviewRenderedRevision = -1;
    }

    private Vector2 GetSelectedViewSize()
    {
        RectTransform view = savedPreviewFlowDirection == ArticleTextFlowDirection.TopToBottom ? verticalView : horizontalView;
        if (view == null) return new Vector2(1200f, 800f);
        Rect rect = view.rect;
        return new Vector2(Mathf.Max(1f, Mathf.Abs(rect.width)), Mathf.Max(1f, Mathf.Abs(rect.height)));
    }

    private static float CalculateViewportPreviewScale(Vector2 viewSize, bool horizontalScroll, float viewportWidth, float viewportHeight)
    {
        if (horizontalScroll)
        {
            // LeftToRight：完整显示 Horizontal View 高度，宽度超出后横向滚动。
            return viewportHeight / Mathf.Max(1f, viewSize.y);
        }

        // TopToBottom：完整显示 Vertical View 宽度，高度超出后纵向滚动。
        return viewportWidth / Mathf.Max(1f, viewSize.x);
    }

    private static string FormatSize(Vector2 size)
    {
        return Mathf.RoundToInt(size.x) + " x " + Mathf.RoundToInt(size.y);
    }

    private static TextAnchor ToGuiAlignment(TextAlignmentOptions value)
    {
        switch (value)
        {
            case TextAlignmentOptions.Top:
            case TextAlignmentOptions.TopJustified:
            case TextAlignmentOptions.TopFlush:
            case TextAlignmentOptions.TopGeoAligned:
                return TextAnchor.UpperCenter;
            case TextAlignmentOptions.TopRight:
                return TextAnchor.UpperRight;
            case TextAlignmentOptions.Left:
            case TextAlignmentOptions.MidlineLeft:
            case TextAlignmentOptions.BottomLeft:
            case TextAlignmentOptions.BaselineLeft:
                return TextAnchor.MiddleLeft;
            case TextAlignmentOptions.Center:
            case TextAlignmentOptions.Midline:
            case TextAlignmentOptions.Capline:
                return TextAnchor.MiddleCenter;
            case TextAlignmentOptions.Right:
            case TextAlignmentOptions.MidlineRight:
            case TextAlignmentOptions.BottomRight:
            case TextAlignmentOptions.BaselineRight:
                return TextAnchor.MiddleRight;
            case TextAlignmentOptions.Bottom:
            case TextAlignmentOptions.BottomJustified:
            case TextAlignmentOptions.BottomFlush:
            case TextAlignmentOptions.BottomGeoAligned:
                return TextAnchor.LowerCenter;
            default:
                return TextAnchor.UpperLeft;
        }
    }

    private void CaptureSavedPreviewStyle()
    {
        savedPreviewFont = font;
        savedPreviewFontSize = Mathf.Max(1, fontSize);
        savedPreviewFlowDirection = flowDirection;
        savedPreviewAlignment = alignment;
        savedPreviewSafeMargin = Mathf.Max(0f, safeMargin);
        savedPreviewNormalTextColor = normalTextColor;
        savedPreviewVerifiedTextColor = verifiedTextColor;
    }

    private void SaveChangesAndPreviewGameLayout()
    {
        if (existingLayoutAsset == null || article == null) return;
        if (previewData == null)
        {
            RefreshPreview();
            if (previewData == null) return;
        }
        SaveChangesToExistingLayout();
        if (existingLayoutAsset == null) return;
        AssetDatabase.SaveAssets();
        LoadExistingLayout();
        RefreshPreview();
        ShowNotification(new GUIContent("已保存，并按 Game 规则刷新预览。"));
    }

    private void BuildLayoutAndAddToCatalog()
    {
        if (previewData == null) RefreshPreview();
        if (previewData == null || styleCatalog == null || article == null) return;

        string currentArticleId = article.ArticleId == null ? string.Empty : article.ArticleId.Trim();
        if (string.IsNullOrEmpty(currentArticleId))
        {
            ShowNotification(new GUIContent("当前 ArticleData 的 Article ID 为空，已取消生成 Layout。"));
            return;
        }
        if (previewData.characters == null || previewData.characters.Count == 0)
        {
            ShowNotification(new GUIContent("当前 Layout 没有字符数据，已取消生成并保护 Catalog。"));
            return;
        }
        previewData.articleId = currentArticleId;

        ArticleLayoutAsset layoutAsset = CreateLayoutAsset(previewData, font, currentArticleId);
        if (layoutAsset == null) return;
        if (!ValidateCreatedLayout(layoutAsset, currentArticleId, previewData.characters.Count))
        {
            string invalidPath = AssetDatabase.GetAssetPath(layoutAsset);
            if (!string.IsNullOrEmpty(invalidPath))
            {
                UnityEngine.Object.DestroyImmediate(layoutAsset, true);
                AssetDatabase.DeleteAsset(invalidPath);
            }
            ShowNotification(new GUIContent("生成的 Layout 校验失败，已删除空资源且未修改 Catalog。"));
            AssetDatabase.SaveAssets();
            return;
        }

        // Builder 使用直接资产写入，不把 ArticleStyleCatalog 加入文本编辑器的全局 Undo 链。
        // 这可以避免逐行换行编辑器的 Ctrl+Z 先撤销 Catalog。
        ArticleStyleDefinition target = FindOrCreateStyle(article.ArticleId);
        target.articleId = article.ArticleId;
        target.layoutAsset = layoutAsset;
        target.font = font;
        target.fontSize = fontSize;
        target.flowDirection = flowDirection;
        target.alignment = alignment;
        target.lineSpacing = lineSpacing;
        target.characterSpacing = characterSpacing;
        // 旧字段保留在资产中兼容旧资源，但新 Builder 样式统一不再使用它们。
        target.columnSpacing = 0f;
        target.rowSpacing = 0f;
        target.safeMargin = safeMargin;
        target.baseRowsPerColumn = rowsPerColumn;
        target.baseCharactersPerRow = charactersPerRow;
        target.normalTextColor = normalTextColor;
        target.verifiedTextColor = verifiedTextColor;
        EditorUtility.SetDirty(styleCatalog);
        AssetDatabase.SaveAssets();
        existingLayoutAsset = layoutAsset;
        LoadExistingLayout();
        // 不在同一 GUI 事件中刷新并切换 Inspector，避免旧 SerializedProperty 失效。
        EditorApplication.delayCall += () =>
        {
            if (styleCatalog != null) Selection.activeObject = styleCatalog;
        };
        ShowNotification(new GUIContent("固定排版已生成并添加到 ArticleStyleCatalog。"));
    }

    private static bool ValidateCreatedLayout(ArticleLayoutAsset asset, string expectedArticleId, int expectedCharacterCount)
    {
        return asset != null &&
               !string.IsNullOrWhiteSpace(asset.articleId) &&
               string.Equals(asset.articleId, expectedArticleId, System.StringComparison.Ordinal) &&
               asset.characters != null &&
               asset.characters.Count == expectedCharacterCount &&
               asset.characters.Count > 0;
    }

    private ArticleStyleDefinition FindOrCreateStyle(string articleId)
    {
        for (int i = 0; i < styleCatalog.Styles.Count; i++)
        {
            ArticleStyleDefinition item = styleCatalog.Styles[i];
            if (item != null && string.Equals(item.articleId, articleId, System.StringComparison.Ordinal)) return item;
        }
        ArticleStyleDefinition defaults = styleCatalog.DefaultStyle;
        ArticleStyleDefinition created = new ArticleStyleDefinition
        {
            articleId = articleId,
            font = defaults != null ? defaults.font : null,
            fontSize = defaults != null ? (int)defaults.fontSize : 48,
            flowDirection = defaults != null ? defaults.flowDirection : ArticleTextFlowDirection.LeftToRight,
            alignment = defaults != null ? defaults.alignment : TextAlignmentOptions.TopLeft,
            lineSpacing = defaults != null ? defaults.lineSpacing : 1f,
            characterSpacing = defaults != null ? defaults.characterSpacing : 0f,
            columnSpacing = defaults != null ? defaults.columnSpacing : 0f,
            rowSpacing = defaults != null ? defaults.rowSpacing : 0f,
            safeMargin = defaults != null ? defaults.safeMargin : 8f,
            baseRowsPerColumn = defaults != null ? defaults.baseRowsPerColumn : 0,
            baseCharactersPerRow = defaults != null ? defaults.baseCharactersPerRow : 0,
            normalTextColor = defaults != null ? defaults.normalTextColor : Color.black,
            verifiedTextColor = defaults != null ? defaults.verifiedTextColor : Color.green
        };
        styleCatalog.EditableStyles.Add(created);
        return created;
    }

    private static ArticleLayoutAsset CreateLayoutAsset(ArticleLayoutAssetData data, TMP_FontAsset font, string fallbackArticleId)
    {
        string root = "Assets/Data/ArticleStyles";
        string generated = root + "/Generated";
        EnsureFolder(root, "Assets/Data", "ArticleStyles");
        EnsureFolder(generated, root, "Generated");
        string resolvedArticleId = string.IsNullOrWhiteSpace(data.articleId) ? fallbackArticleId : data.articleId;
        string safeId = string.IsNullOrWhiteSpace(resolvedArticleId) ? "article" : resolvedArticleId.Replace("/", "_");
        string path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(generated, safeId + "_Layout.asset").Replace("\\", "/"));
        ArticleLayoutAsset asset = CreateInstance<ArticleLayoutAsset>();
        asset.name = safeId + "_Layout";
        asset.articleId = resolvedArticleId;
        asset.font = font;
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
                lineIndex = source.lineIndex,
                slotIndex = source.slotIndex,
                forceBreakAfter = source.forceBreakAfter,
                position = source.position,
                size = source.size,
                order = source.order
            });
        }
        asset.spacingOverrides = CloneSpacingOverrides(data.spacingOverrides);
        if (string.IsNullOrWhiteSpace(resolvedArticleId) || data.characters == null || data.characters.Count == 0)
            return null;

        AssetDatabase.CreateAsset(asset, path);
        AssetDatabase.SaveAssets();
        ArticleLayoutAsset savedAsset = AssetDatabase.LoadAssetAtPath<ArticleLayoutAsset>(path);
        return savedAsset;
    }

    private static void EnsureFolder(string folder, string parent, string name)
    {
        if (!AssetDatabase.IsValidFolder(folder)) AssetDatabase.CreateFolder(parent, name);
    }
}
#endif
