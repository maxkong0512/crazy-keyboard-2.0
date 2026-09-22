using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class CurrentSentenceLayoutBuilderWindow : EditorWindow
{
    private ArticleData _articleData;
    private CurrentSentenceLayoutAsset _layout;
    private int _sentenceIndex;
    private Vector2 _scroll;
    private bool _showIndices;
    private GUIStyle _characterStyle;

    [MenuItem("Crazy Keyboard/Current Sentence Layout Builder")]
    public static void Open()
    {
        GetWindow<CurrentSentenceLayoutBuilderWindow>("Current Sentence Layout");
    }

    private void OnEnable()
    {
        _characterStyle = new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false,
            richText = false
        };
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("当前句布局 Builder", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("使用 ArticleData.Sentences 选择一句话，并按照 CurrentSentenceLayout.asset 的规则预览字符。此窗口不修改 ArticleData。", MessageType.Info);

        _articleData = (ArticleData)EditorGUILayout.ObjectField("Article Data", _articleData, typeof(ArticleData), false);
        _layout = (CurrentSentenceLayoutAsset)EditorGUILayout.ObjectField("Current Sentence Layout", _layout, typeof(CurrentSentenceLayoutAsset), false);

        if (_articleData != null && _articleData.Sentences != null && _articleData.Sentences.Count > 0)
        {
            _sentenceIndex = Mathf.Clamp(EditorGUILayout.IntField("Sentence Index", _sentenceIndex), 0, _articleData.Sentences.Count - 1);
            EditorGUILayout.LabelField("Sentence", _articleData.Sentences[_sentenceIndex].text, EditorStyles.wordWrappedLabel);
        }
        else
        {
            EditorGUILayout.HelpBox("请先选择包含 sentences 的 ArticleData。", MessageType.Warning);
        }

        using (new EditorGUILayout.HorizontalScope())
        {
            _showIndices = EditorGUILayout.ToggleLeft("显示 articleIndex", _showIndices, GUILayout.Width(130));
            if (GUILayout.Button("刷新预览", GUILayout.Width(100))) Repaint();
            if (GUILayout.Button("应用到当前 Stage", GUILayout.Width(130))) ApplyToStage();
        }

        if (_layout == null || _articleData == null)
        {
            return;
        }

        DrawLayoutProperties();
        EditorGUILayout.Space(6f);
        DrawPreview();
    }

    private void DrawLayoutProperties()
    {
        SerializedObject serialized = new SerializedObject(_layout);
        serialized.Update();
        EditorGUILayout.LabelField("当前句 Layout 参数", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serialized.FindProperty("containerSize"), new GUIContent("容器尺寸"));
        EditorGUILayout.PropertyField(serialized.FindProperty("containerAnchoredPosition"), new GUIContent("容器位置"));
        EditorGUILayout.PropertyField(serialized.FindProperty("centerOffset"), new GUIContent("中心偏移"));
        EditorGUILayout.PropertyField(serialized.FindProperty("flowDirection"), new GUIContent("排列方向"));
        EditorGUILayout.PropertyField(serialized.FindProperty("characterSlotSize"), new GUIContent("字符槽尺寸"));
        EditorGUILayout.PropertyField(serialized.FindProperty("characterSpacing"), new GUIContent("字符间距"));
        EditorGUILayout.PropertyField(serialized.FindProperty("lineSpacing"), new GUIContent("行间距"));
        EditorGUILayout.PropertyField(serialized.FindProperty("centerCharacters"), new GUIContent("整体居中"));
        EditorGUILayout.PropertyField(serialized.FindProperty("fontSize"), new GUIContent("字号"));
        EditorGUILayout.PropertyField(serialized.FindProperty("textColor"), new GUIContent("文字颜色"));
        EditorGUILayout.PropertyField(serialized.FindProperty("enterAnimation"), new GUIContent("进入动画"));
        EditorGUILayout.PropertyField(serialized.FindProperty("animationDuration"), new GUIContent("动画时长"));
        EditorGUILayout.PropertyField(serialized.FindProperty("initialScale"), new GUIContent("初始缩放"));
        if (serialized.ApplyModifiedProperties()) Repaint();
    }

    private void DrawPreview()
    {
        ArticleSentenceRange sentence = _articleData.Sentences[_sentenceIndex];
        List<ArticleContentUnit> units = new List<ArticleContentUnit>();
        IReadOnlyList<ArticleContentUnit> allUnits = _articleData.ContentUnits;
        for (int i = 0; i < allUnits.Count; i++)
        {
            ArticleContentUnit unit = allUnits[i];
            if (unit != null && unit.articleIndex >= sentence.startArticleIndex && unit.articleIndex <= sentence.endArticleIndex)
                units.Add(unit);
        }

        Vector2 containerSize = _layout.ContainerSize;
        Rect preview = GUILayoutUtility.GetRect(Mathf.Max(420f, containerSize.x + 80f), Mathf.Max(220f, containerSize.y + 80f), GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(preview, new Color(0.12f, 0.12f, 0.12f));
        Rect content = new Rect(preview.center.x - containerSize.x * 0.5f + _layout.CenterOffset.x, preview.center.y - containerSize.y * 0.5f + _layout.CenterOffset.y, containerSize.x, containerSize.y);
        Handles.color = new Color(0.3f, 0.7f, 1f, 0.9f);
        Handles.DrawSolidRectangleWithOutline(content, new Color(0.15f, 0.25f, 0.35f, 0.18f), new Color(0.3f, 0.7f, 1f, 0.9f));

        _characterStyle.fontSize = Mathf.Max(10, Mathf.RoundToInt(_layout.FontSize * 0.55f));
        _characterStyle.normal.textColor = _layout.TextColor;
        Vector2 slot = _layout.CharacterSlotSize;
        float spacing = _layout.CharacterSpacing;
        for (int i = 0; i < units.Count; i++)
        {
            Vector2 position = CalculatePosition(i, units.Count, slot, spacing, content);
            Rect characterRect = new Rect(position.x - slot.x * 0.5f, position.y - slot.y * 0.5f, slot.x, slot.y);
            GUI.Box(characterRect, GUIContent.none, EditorStyles.helpBox);
            GUI.Label(characterRect, units[i].text, _characterStyle);
            if (_showIndices)
            {
                GUIStyle indexStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter };
                indexStyle.normal.textColor = Color.yellow;
                GUI.Label(new Rect(characterRect.x, characterRect.y - 16f, characterRect.width, 16f), units[i].articleIndex.ToString(), indexStyle);
            }
        }

        EditorGUILayout.LabelField("预览字符数", units.Count.ToString());
        EditorGUILayout.LabelField("注意：预览使用 Unity Editor GUI，运行时仍由 TMP 和 Stage 组件渲染。", EditorStyles.miniLabel);
    }

    private Vector2 CalculatePosition(int index, int count, Vector2 slot, float spacing, Rect content)
    {
        float total;
        switch (_layout.Direction)
        {
            case CurrentSentenceLayoutAsset.FlowDirection.LeftToRight:
                total = count * slot.x + Mathf.Max(0, count - 1) * spacing;
                float startX = content.center.x - (_layout.CenterCharacters ? total * 0.5f : 0f) + slot.x * 0.5f;
                return new Vector2(startX + index * (slot.x + spacing), content.center.y);
            case CurrentSentenceLayoutAsset.FlowDirection.RightToLeft:
                total = count * slot.x + Mathf.Max(0, count - 1) * spacing;
                float rightStart = content.center.x + (_layout.CenterCharacters ? total * 0.5f : 0f) - slot.x * 0.5f;
                return new Vector2(rightStart - index * (slot.x + spacing), content.center.y);
            default:
                total = count * slot.y + Mathf.Max(0, count - 1) * spacing;
                float startY = content.center.y - (_layout.CenterCharacters ? total * 0.5f : 0f) + slot.y * 0.5f;
                return new Vector2(content.center.x, startY + index * (slot.y + spacing));
        }
    }

    private void ApplyToStage()
    {
        CurrentSentenceStageLayoutBinder binder = FindFirstObjectByType<CurrentSentenceStageLayoutBinder>();
        if (binder == null)
        {
            EditorUtility.DisplayDialog("未找到组件", "当前场景中没有 CurrentSentenceStageLayoutBinder。", "确定");
            return;
        }
        Undo.RecordObject(binder, "绑定 Current Sentence Layout");
        binder.SetLayout(_layout);
        EditorUtility.SetDirty(binder);
        Selection.activeObject = binder.gameObject;
    }
}
