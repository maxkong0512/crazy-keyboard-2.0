using UnityEditor;
using UnityEngine;

public sealed class SentenceFocusCurrentSentenceStyleBuilderWindow : EditorWindow
{
    private SentenceFocusCurrentSentenceStyleAsset _style;
    private SerializedObject _serializedStyle;
    private Vector2 _scroll;
    private GUIStyle _labelStyle;
    private GUIStyle _headerStyle;

    [MenuItem("Sentence Focus/Current Sentence Style Builder")]
    public static void Open()
    {
        GetWindow<SentenceFocusCurrentSentenceStyleBuilderWindow>("Current Sentence Style");
    }

    private void OnGUI()
    {
        EnsureStyles();
        EditorGUILayout.LabelField("Sentence Focus Current Sentence Style Builder", _headerStyle);
        EditorGUILayout.HelpBox(
            "本编辑器只编辑当前输入句的文字样式，不显示预览区，也不修改 Sentence 容器的大小、位置或锚点。",
            MessageType.Info);

        EditorGUI.BeginChangeCheck();
        _style = (SentenceFocusCurrentSentenceStyleAsset)EditorGUILayout.ObjectField(
            "Current Sentence Style", _style, typeof(SentenceFocusCurrentSentenceStyleAsset), false);
        if (EditorGUI.EndChangeCheck())
        {
            _serializedStyle = _style == null ? null : new SerializedObject(_style);
        }

        if (_style == null)
        {
            EditorGUILayout.HelpBox(
                "请先创建并选择 SentenceFocusCurrentSentenceStyle.asset。",
                MessageType.Warning);
            return;
        }

        if (_serializedStyle == null || _serializedStyle.targetObject != _style)
        {
            _serializedStyle = new SerializedObject(_style);
        }

        _serializedStyle.Update();
        _scroll = EditorGUILayout.BeginScrollView(_scroll);
        EditorGUILayout.LabelField("当前句文字样式", _headerStyle);
        Property("font", "字体");
        Property("fontSize", "字号");
        Property("characterSpacing", "字距");
        Property("lineSpacing", "行距");
        Property("alignment", "对齐方式");
        Property("textColor", "文字颜色");
        EditorGUILayout.EndScrollView();

        if (_serializedStyle.ApplyModifiedProperties())
        {
            EditorUtility.SetDirty(_style);
        }

        EditorGUILayout.Space(8f);
        using (new EditorGUILayout.HorizontalScope())
        {
            if (GUILayout.Button("保存当前句样式"))
            {
                SaveStyle();
            }

            if (GUILayout.Button("重新读取资源"))
            {
                _serializedStyle.Update();
                Repaint();
            }
        }
    }

    private void Property(string propertyName, string displayName)
    {
        SerializedProperty property = _serializedStyle.FindProperty(propertyName);
        if (property != null)
        {
            EditorGUILayout.PropertyField(property, new GUIContent(displayName));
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

    private void SaveStyle()
    {
        if (_style == null)
        {
            return;
        }

        EditorUtility.SetDirty(_style);
        AssetDatabase.SaveAssets();
        AssetDatabase.Refresh();
        Debug.Log("已保存当前句样式：" + _style.name, _style);
    }
}
