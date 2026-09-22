using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

public sealed class VerifiedTextLayout2BuilderWindow : EditorWindow
{
    private ArticleData _articleData;
    private VerifiedTextLayout2Asset _layout;
    private Vector2 _scroll;
    private bool _showIndices = true;
    private bool _showUnconfigured = true;
    private int _previewProgress = -1;
    private int _draggingElement = -1;
    private Vector2 _lastMousePosition;
    private GUIStyle _characterStyle;

    [MenuItem("Crazy Keyboard/Verified Text Layout 2 Builder")]
    public static void Open()
    {
        GetWindow<VerifiedTextLayout2BuilderWindow>("Verified Text Layout 2");
    }

    private void OnEnable()
    {
        _characterStyle = new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleCenter,
            wordWrap = false
        };
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField("已验证文字 Layout2 Builder", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("Layout2 为 ArticleData 中的 articleIndex 保存历史文字固定位置。拖动预览字符即可修改对应 CharacterLayout。", MessageType.Info);

        _articleData = (ArticleData)EditorGUILayout.ObjectField("Article Data", _articleData, typeof(ArticleData), false);
        _layout = (VerifiedTextLayout2Asset)EditorGUILayout.ObjectField("Verified Text Layout2", _layout, typeof(VerifiedTextLayout2Asset), false);

        using (new EditorGUILayout.HorizontalScope())
        {
            _showIndices = EditorGUILayout.ToggleLeft("显示 articleIndex", _showIndices, GUILayout.Width(130));
            _showUnconfigured = EditorGUILayout.ToggleLeft("显示未配置字符", _showUnconfigured, GUILayout.Width(130));
            if (GUILayout.Button("刷新预览", GUILayout.Width(100))) Repaint();
        }

        if (_articleData == null || _layout == null)
        {
            EditorGUILayout.HelpBox("请同时选择 ArticleData 和 VerifiedTextLayout2Asset。", MessageType.Warning);
            return;
        }

        if (!string.IsNullOrEmpty(_layout.ArticleId) && _layout.ArticleId != _articleData.ArticleId)
        {
            EditorGUILayout.HelpBox("ArticleId 不一致：Layout2=" + _layout.ArticleId + "，ArticleData=" + _articleData.ArticleId, MessageType.Error);
        }

        EditorGUILayout.Space(6f);
        using (new EditorGUILayout.HorizontalScope())
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.Width(position.width * 0.58f)))
            {
                EditorGUILayout.LabelField("Layout2 可视化预览", EditorStyles.boldLabel);
                DrawPreview();
            }

            using (new EditorGUILayout.VerticalScope("box", GUILayout.ExpandWidth(true)))
            {
                EditorGUILayout.LabelField("Layout2 参数", EditorStyles.boldLabel);
                _scroll = EditorGUILayout.BeginScrollView(_scroll, GUILayout.ExpandHeight(true));
                DrawAssetProperties();
                EditorGUILayout.EndScrollView();
            }
        }

        EditorGUILayout.Space(6f);
        DrawToolbar();
    }

    private void DrawAssetProperties()
    {
        SerializedObject serialized = new SerializedObject(_layout);
        serialized.Update();
        EditorGUILayout.LabelField("历史 Layout2 参数", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(serialized.FindProperty("articleId"), new GUIContent("Article Id"));
        EditorGUILayout.PropertyField(serialized.FindProperty("font"), new GUIContent("字体"));
        EditorGUILayout.PropertyField(serialized.FindProperty("fontSize"), new GUIContent("字号"));
        EditorGUILayout.PropertyField(serialized.FindProperty("textColor"), new GUIContent("文字颜色"));
        EditorGUILayout.PropertyField(serialized.FindProperty("enterAnimation"), new GUIContent("进入动画"));
        EditorGUILayout.PropertyField(serialized.FindProperty("animationDuration"), new GUIContent("动画时长"));
        EditorGUILayout.PropertyField(serialized.FindProperty("initialScale"), new GUIContent("初始缩放"));
        EditorGUILayout.PropertyField(serialized.FindProperty("containerSize"), new GUIContent("历史容器尺寸"));
        EditorGUILayout.PropertyField(serialized.FindProperty("containerAnchoredPosition"), new GUIContent("历史容器位置"));
        EditorGUILayout.PropertyField(serialized.FindProperty("centerOffset"), new GUIContent("中心偏移"));
        EditorGUILayout.Space(8f);
        EditorGUILayout.LabelField("按句分行排版", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox("网格模式按 ArticleData.Sentences 分行；每句独立居中。固定列数和固定行数仅保留用于旧资源兼容，不参与按句排版。", MessageType.Info);
        EditorGUILayout.PropertyField(serialized.FindProperty("layoutMode"), new GUIContent("排版模式"));
        EditorGUILayout.PropertyField(serialized.FindProperty("readingDirection"), new GUIContent("阅读方向"));
        EditorGUILayout.PropertyField(serialized.FindProperty("characterSlotSize"), new GUIContent("字符槽尺寸"));
        EditorGUILayout.PropertyField(serialized.FindProperty("characterSpacing"), new GUIContent("句内字符间距"));
        EditorGUILayout.PropertyField(serialized.FindProperty("lineSpacing"), new GUIContent("句子行间距"));
        EditorGUILayout.PropertyField(serialized.FindProperty("horizontalMargin"), new GUIContent("水平边距"));
        EditorGUILayout.PropertyField(serialized.FindProperty("verticalMargin"), new GUIContent("垂直边距"));
        EditorGUILayout.PropertyField(serialized.FindProperty("includePunctuation"), new GUIContent("标点占用字符槽"));
        EditorGUILayout.PropertyField(serialized.FindProperty("centerLayout"), new GUIContent("每句独立居中"));
        if (serialized.ApplyModifiedProperties()) Repaint();
    }

    private void DrawToolbar()
    {
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("自动创建缺失字符位置")) AutoCreateMissingLayouts();
            if (GUILayout.Button("根据规则自动排版")) AutoArrange();
            if (GUILayout.Button("保存 Layout2")) SaveLayout();
            if (GUILayout.Button("应用到场景")) ApplyToScene();
        }

        int total = _articleData.ContentUnits == null ? 0 : _articleData.ContentUnits.Count;
        _previewProgress = EditorGUILayout.IntSlider("预览验证进度（-1=全部）", _previewProgress, -1, Mathf.Max(-1, total - 1));
    }

    private void DrawPreview()
    {
        IReadOnlyList<VerifiedTextLayout2Asset.CharacterLayout> layouts = _layout.Characters;
        Vector2 size = _layout.ContainerSize;
        float availableWidth = Mathf.Max(360f, position.width * 0.58f - 30f);
        float previewWidth = Mathf.Min(availableWidth, Mathf.Max(360f, size.x + 40f));
        float previewHeight = Mathf.Clamp(previewWidth * size.y / Mathf.Max(1f, size.x), 320f, 620f);
        Rect preview = GUILayoutUtility.GetRect(previewWidth, previewHeight, GUILayout.ExpandWidth(true));
        EditorGUI.DrawRect(preview, new Color(0.1f, 0.1f, 0.1f));
        float scale = Mathf.Min((preview.width - 24f) / Mathf.Max(1f, size.x), (preview.height - 24f) / Mathf.Max(1f, size.y));
        Rect content = new Rect(preview.center.x - size.x * scale * 0.5f + _layout.CenterOffset.x * scale, preview.center.y - size.y * scale * 0.5f + _layout.CenterOffset.y * scale, size.x * scale, size.y * scale);
        Handles.DrawSolidRectangleWithOutline(content, new Color(0.18f, 0.24f, 0.18f, 0.25f), new Color(0.3f, 0.8f, 0.4f, 0.9f));

        _characterStyle.fontSize = Mathf.Clamp(Mathf.RoundToInt(_layout.FontSize * 0.55f * scale), 8, 32);
        _characterStyle.normal.textColor = _layout.TextColor;
        Event currentEvent = Event.current;
        bool gridMode = _layout.Mode != VerifiedTextLayout2Asset.LayoutMode.Manual;
        List<VerifiedTextGridLayoutUtility.Placement> placements = gridMode
            ? VerifiedTextGridLayoutUtility.Calculate(_layout, _articleData)
            : new List<VerifiedTextGridLayoutUtility.Placement>();

        for (int i = 0; i < (_articleData.ContentUnits == null ? 0 : _articleData.ContentUnits.Count); i++)
        {
            ArticleContentUnit unit = _articleData.ContentUnits[i];
            if (unit == null || string.IsNullOrEmpty(unit.text)) continue;
            VerifiedTextLayout2Asset.CharacterLayout manualLayout = null;
            if (!gridMode && !TryGetLayout(unit.articleIndex, out manualLayout)) continue;
            if (_previewProgress >= 0 && unit.articleIndex > _previewProgress) continue;
            if (!gridMode && !_layout.IncludePunctuation && !unit.isTypeable) continue;

            Vector2 position;
            Vector2 slot;
            float rotation;
            int layoutIndex = -1;
            if (gridMode)
            {
                if (!TryGetPlacement(placements, unit.articleIndex, out VerifiedTextGridLayoutUtility.Placement placement)) continue;
                position = placement.Position;
                slot = placement.Size;
                rotation = placement.Rotation;
            }
            else
            {
                position = manualLayout.anchoredPosition;
                slot = manualLayout.sizeDelta;
                rotation = manualLayout.rotation;
                layoutIndex = FindLayoutIndex(unit.articleIndex);
            }

            Vector2 center = content.center + position * scale;
            Vector2 scaledSize = slot * scale;
            Rect characterRect = new Rect(center.x - scaledSize.x * 0.5f, center.y - scaledSize.y * 0.5f, scaledSize.x, scaledSize.y);
            GUI.Box(characterRect, GUIContent.none, EditorStyles.helpBox);
            GUI.Label(characterRect, unit.text, _characterStyle);
            if (_showIndices)
            {
                GUIStyle indexStyle = new GUIStyle(EditorStyles.miniLabel) { alignment = TextAnchor.UpperCenter, fontSize = Mathf.Clamp(Mathf.RoundToInt(10f * scale), 7, 14) };
                indexStyle.normal.textColor = Color.yellow;
                GUI.Label(new Rect(characterRect.x, characterRect.y - 14f, characterRect.width, 14f), unit.articleIndex.ToString(), indexStyle);
            }

            if (!gridMode && currentEvent.type == EventType.MouseDown && currentEvent.button == 0 && characterRect.Contains(currentEvent.mousePosition))
            {
                _draggingElement = layoutIndex;
                _lastMousePosition = currentEvent.mousePosition;
                GUIUtility.hotControl = GUIUtility.GetControlID(FocusType.Passive);
                currentEvent.Use();
            }
        }

        if (!gridMode && _draggingElement >= 0 && _draggingElement < layouts.Count)
        {
            if (currentEvent.type == EventType.MouseDrag && currentEvent.button == 0)
            {
                Vector2 delta = (currentEvent.mousePosition - _lastMousePosition) / Mathf.Max(0.0001f, scale);
                SerializedObject serialized = new SerializedObject(_layout);
                SerializedProperty element = serialized.FindProperty("characters").GetArrayElementAtIndex(_draggingElement);
                SerializedProperty position = element.FindPropertyRelative("anchoredPosition");
                Undo.RecordObject(_layout, "移动 Layout2 字符");
                position.vector2Value += delta;
                serialized.ApplyModifiedProperties();
                _lastMousePosition = currentEvent.mousePosition;
                Repaint();
                currentEvent.Use();
            }
            if (currentEvent.type == EventType.MouseUp)
            {
                _draggingElement = -1;
                GUIUtility.hotControl = 0;
                currentEvent.Use();
            }
        }

        EditorGUILayout.LabelField("已配置字符数", layouts.Count.ToString());
        EditorGUILayout.LabelField(gridMode ? "网格模式：预览直接使用运行时共享排版算法。Manual 模式才允许拖动字符。" : "手动模式：拖动字符会修改 CharacterLayout.anchoredPosition；修改后点击“保存 Layout2”。", EditorStyles.miniLabel);
    }

    private bool TryGetLayout(int articleIndex, out VerifiedTextLayout2Asset.CharacterLayout layout)
    {
        layout = null;
        if (_layout.Characters == null) return false;
        for (int i = 0; i < _layout.Characters.Count; i++)
        {
            VerifiedTextLayout2Asset.CharacterLayout candidate = _layout.Characters[i];
            if (candidate != null && candidate.articleIndex == articleIndex)
            {
                layout = candidate;
                return true;
            }
        }
        return false;
    }

    private int FindLayoutIndex(int articleIndex)
    {
        if (_layout.Characters == null) return -1;
        for (int i = 0; i < _layout.Characters.Count; i++)
        {
            VerifiedTextLayout2Asset.CharacterLayout candidate = _layout.Characters[i];
            if (candidate != null && candidate.articleIndex == articleIndex)
                return i;
        }
        return -1;
    }

    private bool TryGetPlacement(List<VerifiedTextGridLayoutUtility.Placement> placements, int articleIndex, out VerifiedTextGridLayoutUtility.Placement placement)
    {
        for (int i = 0; i < placements.Count; i++)
        {
            if (placements[i].ArticleIndex == articleIndex)
            {
                placement = placements[i];
                return true;
            }
        }
        placement = default;
        return false;
    }

    private bool TryGetUnit(int articleIndex, out ArticleContentUnit unit)
    {
        unit = null;
        if (_articleData.ContentUnits == null) return false;
        for (int i = 0; i < _articleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit candidate = _articleData.ContentUnits[i];
            if (candidate != null && candidate.articleIndex == articleIndex)
            {
                unit = candidate;
                return true;
            }
        }
        return false;
    }

    private void AutoCreateMissingLayouts()
    {
        SerializedObject serialized = new SerializedObject(_layout);
        serialized.Update();
        SerializedProperty characters = serialized.FindProperty("characters");
        HashSet<int> existing = new HashSet<int>();
        for (int i = 0; i < characters.arraySize; i++)
            existing.Add(characters.GetArrayElementAtIndex(i).FindPropertyRelative("articleIndex").intValue);

        int added = 0;
        for (int i = 0; i < _articleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = _articleData.ContentUnits[i];
            if (unit == null || existing.Contains(unit.articleIndex)) continue;
            characters.InsertArrayElementAtIndex(characters.arraySize);
            SerializedProperty element = characters.GetArrayElementAtIndex(characters.arraySize - 1);
            element.FindPropertyRelative("articleIndex").intValue = unit.articleIndex;
            element.FindPropertyRelative("sizeDelta").vector2Value = _layout.CharacterSlotSize;
            added++;
        }
        serialized.ApplyModifiedProperties();
        EditorUtility.SetDirty(_layout);
        Repaint();
        Debug.Log("VerifiedTextLayout2Builder：已添加 " + added + " 个缺失字符位置。", _layout);
    }

    private void AutoArrange()
    {
        if (_layout.Mode == VerifiedTextLayout2Asset.LayoutMode.Manual)
        {
            EditorUtility.DisplayDialog("当前为手动模式", "请将排版模式改为 HorizontalGrid 或 VerticalGrid 后再执行自动排版。", "确定");
            return;
        }

        List<VerifiedTextGridLayoutUtility.Placement> placements = VerifiedTextGridLayoutUtility.Calculate(_layout, _articleData);
        if (placements.Count == 0)
        {
            return;
        }

        SerializedObject serialized = new SerializedObject(_layout);
        serialized.Update();
        SerializedProperty characters = serialized.FindProperty("characters");
        Dictionary<int, int> elementByArticleIndex = new Dictionary<int, int>();
        for (int i = 0; i < characters.arraySize; i++)
        {
            int articleIndex = characters.GetArrayElementAtIndex(i).FindPropertyRelative("articleIndex").intValue;
            elementByArticleIndex[articleIndex] = i;
        }

        for (int i = 0; i < placements.Count; i++)
        {
            VerifiedTextGridLayoutUtility.Placement placement = placements[i];
            if (!elementByArticleIndex.TryGetValue(placement.ArticleIndex, out int elementIndex))
            {
                continue;
            }

            SerializedProperty element = characters.GetArrayElementAtIndex(elementIndex);
            element.FindPropertyRelative("anchoredPosition").vector2Value = placement.Position;
            element.FindPropertyRelative("sizeDelta").vector2Value = placement.Size;
            element.FindPropertyRelative("rotation").floatValue = placement.Rotation;
        }

        serialized.ApplyModifiedProperties();
        EditorUtility.SetDirty(_layout);
        Repaint();
    }

    private bool IsTypeable(int articleIndex)
    {
        if (_articleData == null || _articleData.ContentUnits == null)
            return false;
        for (int i = 0; i < _articleData.ContentUnits.Count; i++)
        {
            ArticleContentUnit unit = _articleData.ContentUnits[i];
            if (unit != null && unit.articleIndex == articleIndex)
                return unit.isTypeable;
        }
        return false;
    }

    private void SaveLayout()
    {
        EditorUtility.SetDirty(_layout);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("VerifiedTextLayout2Builder：Layout2 已保存。", _layout);
    }

    private void ApplyToScene()
    {
        VerifiedTextLayout2Controller controller = FindFirstObjectByType<VerifiedTextLayout2Controller>();
        if (controller == null)
        {
            EditorUtility.DisplayDialog("未找到组件", "当前场景中没有 VerifiedTextLayout2Controller。", "确定");
            return;
        }
        Selection.activeObject = controller.gameObject;
        EditorUtility.DisplayDialog("请手动绑定", "请将当前 Layout2 拖入 VerifiedTextLayout2Controller 的 Layout2 字段，并确认 ArticleData 与 Layout2 的 articleId 一致。", "确定");
    }
}
