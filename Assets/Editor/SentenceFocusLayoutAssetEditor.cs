using UnityEditor;
using UnityEngine;

[CustomEditor(typeof(SentenceFocusLayoutAsset))]
public sealed class SentenceFocusLayoutAssetEditor : Editor
{
    private SerializedProperty _layoutId;
    private SerializedProperty _titleStyle;
    private SerializedProperty _authorStyle;
    private SerializedProperty _bodyStyle;
    private SerializedProperty _sentenceSpacing;
    private SerializedProperty _characterSpacing;
    private SerializedProperty _includePunctuation;
    private SerializedProperty _breakLineBySentence;
    private SerializedProperty _enterAnimation;
    private SerializedProperty _animationDuration;
    private SerializedProperty _initialScale;

    private void OnEnable()
    {
        _layoutId = serializedObject.FindProperty("layoutId");
        _titleStyle = serializedObject.FindProperty("titleStyle");
        _authorStyle = serializedObject.FindProperty("authorStyle");
        _bodyStyle = serializedObject.FindProperty("bodyStyle");
        _sentenceSpacing = serializedObject.FindProperty("sentenceSpacing");
        _characterSpacing = serializedObject.FindProperty("characterSpacing");
        _includePunctuation = serializedObject.FindProperty("includePunctuation");
        _breakLineBySentence = serializedObject.FindProperty("breakLineBySentence");
        _enterAnimation = serializedObject.FindProperty("enterAnimation");
        _animationDuration = serializedObject.FindProperty("animationDuration");
        _initialScale = serializedObject.FindProperty("initialScale");
    }

    public override void OnInspectorGUI()
    {
        serializedObject.Update();

        EditorGUILayout.LabelField("布局身份", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_layoutId, new GUIContent("Layout Id"));
        EditorGUILayout.Space(6f);

        DrawStyle("标题单行", _titleStyle, true, true);
        DrawStyle("作者单行", _authorStyle, true, true);
        DrawStyle("正文区域", _bodyStyle, false, false);

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("历史正文排版", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_sentenceSpacing, new GUIContent("Sentence Spacing"));
        EditorGUILayout.PropertyField(serializedObject.FindProperty("lineHeight"), new GUIContent("Line Height (Min 10)"));
        EditorGUILayout.HelpBox("Line Height 是每个历史句子行的基础高度，数值越小句子越紧；最小值为 10。Sentence Spacing 只表示句子之间额外增加的距离。", MessageType.Info);
        EditorGUILayout.PropertyField(_characterSpacing, new GUIContent("Character Spacing"));
        EditorGUILayout.PropertyField(_includePunctuation, new GUIContent("Include Punctuation"));
        if (_breakLineBySentence != null)
        {
            EditorGUILayout.PropertyField(_breakLineBySentence, new GUIContent("Break Line By Sentence"));
        }
        else
        {
            EditorGUILayout.HelpBox("Break Line By Sentence 字段尚未完成重新编译，请等待 Unity 编译完成后重新选择资源。", MessageType.Warning);
        }

        EditorGUILayout.Space(6f);
        EditorGUILayout.LabelField("历史字符动画", EditorStyles.boldLabel);
        EditorGUILayout.PropertyField(_enterAnimation, new GUIContent("Enter Animation"));
        EditorGUILayout.PropertyField(_animationDuration, new GUIContent("Animation Duration"));
        EditorGUILayout.PropertyField(_initialScale, new GUIContent("Initial Scale"));

        serializedObject.ApplyModifiedProperties();
    }

    private static void DrawStyle(string title, SerializedProperty style, bool includeCharacterSpacing, bool includeLineSpacing)
    {
        if (style == null)
        {
            EditorGUILayout.HelpBox("缺少样式字段：" + title, MessageType.Error);
            return;
        }

        EditorGUILayout.LabelField(title, EditorStyles.boldLabel);
        EditorGUI.indentLevel++;
        EditorGUILayout.PropertyField(style.FindPropertyRelative("font"), new GUIContent("Font"));
        EditorGUILayout.PropertyField(style.FindPropertyRelative("fontSize"), new GUIContent("Font Size"));
        EditorGUILayout.PropertyField(style.FindPropertyRelative("color"), new GUIContent("Color"));
        if (includeCharacterSpacing)
        {
            EditorGUILayout.PropertyField(style.FindPropertyRelative("characterSpacing"), new GUIContent("Character Spacing"));
        }
        if (includeLineSpacing)
        {
            EditorGUILayout.PropertyField(style.FindPropertyRelative("lineSpacing"), new GUIContent("Line Spacing"));
        }
        EditorGUILayout.PropertyField(style.FindPropertyRelative("alignment"), new GUIContent("Alignment"));
        EditorGUI.indentLevel--;
    }
}

// 正文由独立字符 RectTransform 手动排列；正文样式中的字距和行距不参与句内/句间排版。
// 正文的实际间距统一由 SentenceFocusLayoutAsset.characterSpacing 和 sentenceSpacing 控制。
// 保留序列化字段是为了兼容已有 Layout 资源，但不在正文区域 Inspector 中显示。
