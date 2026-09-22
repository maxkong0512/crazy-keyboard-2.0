using UnityEditor;
using UnityEngine;

public sealed class SentenceFocusLayoutStyleBuilderWindow : EditorWindow
{
    private SentenceFocusArticleData _articleData;
    private SentenceFocusLayoutCatalog _catalog;
    private SentenceFocusLayoutAsset _layout;
    private SerializedObject _serializedLayout;
    private Vector2 _scroll;
    private GUIStyle _labelStyle;
    private GUIStyle _headerStyle;

    [MenuItem("Sentence Focus/Layout Style Builder")]
    public static void Open()
    {
        GetWindow<SentenceFocusLayoutStyleBuilderWindow>("Sentence Focus Layout Style");
    }

    private void OnGUI()
    {
        EnsureStyles();
        EditorGUILayout.LabelField("Sentence Focus Layout Style Builder", _headerStyle);
        EditorGUILayout.HelpBox(
            "本编辑器不显示预览区，只编辑并保存标题、作者和正文三组样式。Article Data 仅用于读取 layoutId。",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();
        _articleData = (SentenceFocusArticleData)EditorGUILayout.ObjectField(
            "Article Data", _articleData, typeof(SentenceFocusArticleData), false);
        _catalog = (SentenceFocusLayoutCatalog)EditorGUILayout.ObjectField(
            "Layout Catalog", _catalog, typeof(SentenceFocusLayoutCatalog), false);
        if (EditorGUI.EndChangeCheck())
        {
            ResolveLayoutFromArticle();
        }

        if (_articleData != null)
        {
            EditorGUILayout.LabelField("Article Id", _articleData.ArticleId ?? string.Empty, _labelStyle);
            EditorGUILayout.LabelField("Layout Id", _articleData.LayoutId ?? string.Empty, _labelStyle);
            EditorGUILayout.LabelField("Title", _articleData.Title ?? string.Empty, _labelStyle);
            EditorGUILayout.LabelField("Author", _articleData.AuthorName ?? string.Empty, _labelStyle);
        }

        _layout = (SentenceFocusLayoutAsset)EditorGUILayout.ObjectField(
            "Target Layout", _layout, typeof(SentenceFocusLayoutAsset), false);

        if (_layout == null)
        {
            EditorGUILayout.HelpBox(
                "请选择 Article Data 和 Layout Catalog，或直接指定 Target Layout。",
                MessageType.Warning);
            return;
        }

        _serializedLayout = _serializedLayout != null && _serializedLayout.targetObject == _layout
            ? _serializedLayout
            : new SerializedObject(_layout);
        _serializedLayout.Update();

        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        DrawStyleGroup("标题样式（单独一行）", "titleStyle", true, false);
        EditorGUILayout.Space(8f);
        DrawStyleGroup("作者样式（单独一行）", "authorStyle", true, false);
        EditorGUILayout.Space(8f);
        DrawStyleGroup("正文样式", "bodyStyle", false, false);
        EditorGUILayout.Space(8f);
        DrawHistorySettings();
        EditorGUILayout.EndScrollView();

        if (_serializedLayout.ApplyModifiedProperties())
        {
            EditorUtility.SetDirty(_layout);
        }

        EditorGUILayout.Space(8f);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("保存样式"))
            {
                SaveLayout();
            }

            if (GUILayout.Button("重新读取资源"))
            {
                _serializedLayout.Update();
                Repaint();
            }
        }
    }

    private void EnsureStyles()
    {
        if (_labelStyle == null)
        {
            _labelStyle = new GUIStyle
            {
                alignment = TextAnchor.MiddleLeft,
                wordWrap = false
            };
        }

        if (_headerStyle == null)
        {
            _headerStyle = new GUIStyle(_labelStyle)
            {
                fontStyle = FontStyle.Bold
            };
        }
    }

    private void DrawStyleGroup(string title, string propertyName, bool includeCharacterSpacing, bool includeLineSpacing)
    {
        SerializedProperty style = _serializedLayout.FindProperty(propertyName);
        if (style == null)
        {
            EditorGUILayout.HelpBox("缺少样式字段：" + propertyName, MessageType.Error);
            return;
        }

        EditorGUILayout.LabelField(title, _headerStyle);
        EditorGUILayout.PropertyField(style.FindPropertyRelative("font"), new GUIContent("字体"));
        EditorGUILayout.PropertyField(style.FindPropertyRelative("fontSize"), new GUIContent("字号"));
        if (includeCharacterSpacing)
        {
            EditorGUILayout.PropertyField(style.FindPropertyRelative("characterSpacing"), new GUIContent("字距"));
        }
        if (includeLineSpacing)
        {
            EditorGUILayout.PropertyField(style.FindPropertyRelative("lineSpacing"), new GUIContent("行距"));
        }
        EditorGUILayout.PropertyField(style.FindPropertyRelative("alignment"), new GUIContent("对齐方式"));
    }

    private void DrawHistorySettings()
    {
        EditorGUILayout.LabelField("历史正文排版", _headerStyle);
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("sentenceSpacing"), new GUIContent("句子间距"));
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("lineHeight"), new GUIContent("句子行高（最小 10）"));
        EditorGUILayout.HelpBox("句子行高控制每个历史句子行的基础高度，数值越小句子越紧；最小值为 10。句子间距只表示句子之间额外增加的距离。", MessageType.Info);
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("characterSpacing"), new GUIContent("正文字符间距"));
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("includePunctuation"), new GUIContent("显示标点"));
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("enterAnimation"), new GUIContent("进入动画"));
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("animationDuration"), new GUIContent("动画时长"));
        EditorGUILayout.PropertyField(_serializedLayout.FindProperty("initialScale"), new GUIContent("初始缩放"));
    }

    private void ResolveLayoutFromArticle()
    {
        if (_articleData == null || _catalog == null)
        {
            return;
        }

        SentenceFocusLayoutAsset resolved;
        if (_catalog.TryGetLayout(_articleData.LayoutId, out resolved))
        {
            _layout = resolved;
        }
        else
        {
            _layout = null;
            Debug.LogWarning("Sentence Focus Layout Catalog 中没有找到 layoutId=" + _articleData.LayoutId);
        }
    }

    private void SaveLayout()
    {
        if (_layout == null)
        {
            return;
        }

        EditorUtility.SetDirty(_layout);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已保存 Sentence Focus Layout：" + _layout.name, _layout);
    }
}
