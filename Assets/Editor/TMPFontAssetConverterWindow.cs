#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using TMPro;
using UnityEditor;
using UnityEngine.TextCore;
using UnityEngine.TextCore.LowLevel;
using UnityEditor.TextCore.LowLevel;
using UnityEngine;

/// <summary>
/// 使用 TMP_FontAsset 官方 API 从原始 TTF/OTF 创建真正的 TMP_FontAsset。
/// 用于规避 Unity 6 TextCore FontAsset 与 TMP_FontAsset 类型不兼容的问题。
/// </summary>
public sealed class TMPFontAssetConverterWindow : EditorWindow
{
    private Font sourceFont;
    private TextAsset characterFile;
    private string characterSequence = "0123456789abcdefghijklmnopqrstuvwxyzABCDEFGHIJKLMNOPQRSTUVWXYZ，。！？：；、“”‘’（）《》「」";
    private int samplingPointSize = 90;
    private int atlasPadding = 8;
    private int atlasWidth = 4096;
    private int atlasHeight = 4096;
    private GlyphRenderMode renderMode = GlyphRenderMode.SDFAA;
    private AtlasPopulationMode populationMode = AtlasPopulationMode.Static;
    private bool includeFontFeatures;
    private bool enableMultiAtlasSupport = true;
    private string outputFolder = "Assets/Fonts/TMP";
    private string outputName = "TMP_FontAsset";
    private Vector2 scroll;

    [MenuItem("Crazy Keyboard/TMP Font Asset Converter")]
    private static void Open()
    {
        GetWindow<TMPFontAssetConverterWindow>("TMP Font Converter");
    }

    private void OnGUI()
    {
        scroll = EditorGUILayout.BeginScrollView(scroll);
        EditorGUILayout.LabelField("TMP Font Asset Converter", EditorStyles.boldLabel);
        EditorGUILayout.HelpBox(
            "从 TTF/OTF 生成 TMPro.TMP_FontAsset。生成后的资源可直接拖入 TextMeshProUGUI.font 和 Article Layout Builder.Font。",
            MessageType.Info);

        sourceFont = (Font)EditorGUILayout.ObjectField("Source Font File", sourceFont, typeof(Font), false);
        characterFile = (TextAsset)EditorGUILayout.ObjectField("Characters From File", characterFile, typeof(TextAsset), false);
        characterSequence = EditorGUILayout.TextArea(characterSequence, GUILayout.MinHeight(70f));

        samplingPointSize = Mathf.Clamp(EditorGUILayout.IntField("Sampling Point Size", samplingPointSize), 16, 512);
        atlasPadding = Mathf.Clamp(EditorGUILayout.IntField("Padding", atlasPadding), 0, 64);
        atlasWidth = DrawAtlasSize("Atlas Width", atlasWidth);
        atlasHeight = DrawAtlasSize("Atlas Height", atlasHeight);
        renderMode = (GlyphRenderMode)EditorGUILayout.EnumPopup("Render Mode", renderMode);
        populationMode = (AtlasPopulationMode)EditorGUILayout.EnumPopup("Atlas Population Mode", populationMode);
        includeFontFeatures = EditorGUILayout.Toggle("Get Font Features", includeFontFeatures);
        enableMultiAtlasSupport = EditorGUILayout.Toggle("Enable Multi Atlas", enableMultiAtlasSupport);

        EditorGUILayout.Space(8f);
        outputFolder = EditorGUILayout.TextField("Output Folder", outputFolder);
        outputName = EditorGUILayout.TextField("Output Name", outputName);

        EditorGUILayout.Space(8f);
        using (new EditorGUI.DisabledScope(sourceFont == null))
        {
            if (GUILayout.Button("Generate TMP Font Asset", GUILayout.Height(32f)))
                Generate();
        }

        EditorGUILayout.EndScrollView();
    }

    private static int DrawAtlasSize(string label, int value)
    {
        int[] sizes = { 512, 1024, 2048, 4096, 8192 };
        int index = Array.IndexOf(sizes, value);
        if (index < 0) index = 3;
        index = EditorGUILayout.Popup(label, index, new[] { "512", "1024", "2048", "4096", "8192" });
        return sizes[Mathf.Clamp(index, 0, sizes.Length - 1)];
    }

    private void Generate()
    {
        if (sourceFont == null)
        {
            EditorUtility.DisplayDialog("TMP Font Converter", "请选择原始 TTF/OTF 字体文件。", "确定");
            return;
        }

        string characters = characterFile != null ? characterFile.text : characterSequence;
        characters = RemoveDuplicateCharacters(characters);
        if (string.IsNullOrEmpty(characters))
        {
            EditorUtility.DisplayDialog("TMP Font Converter", "字符集为空，无法生成 Font Atlas。", "确定");
            return;
        }

        EnsureFolder(outputFolder);
        string safeName = string.IsNullOrWhiteSpace(outputName) ? sourceFont.name + " TMP SDF" : outputName.Trim();
        string path = AssetDatabase.GenerateUniqueAssetPath(Path.Combine(outputFolder, safeName + ".asset").Replace("\\", "/"));

        TMP_FontAsset fontAsset = TMP_FontAsset.CreateFontAsset(
            sourceFont,
            samplingPointSize,
            atlasPadding,
            renderMode,
            atlasWidth,
            atlasHeight,
            populationMode,
            enableMultiAtlasSupport);

        if (fontAsset == null)
        {
            EditorUtility.DisplayDialog("TMP Font Converter", "TMP_FontAsset 创建失败。请确认原始字体已正确导入。", "确定");
            return;
        }

        string missingCharacters;
        bool success = fontAsset.TryAddCharacters(characters, out missingCharacters, includeFontFeatures);
        if (!success && fontAsset.characterTable.Count == 0)
        {
            DestroyImmediate(fontAsset);
            EditorUtility.DisplayDialog("TMP Font Converter", "Font Atlas 生成失败。请减少字符数量或增大图集分辨率。", "确定");
            return;
        }

        fontAsset.name = Path.GetFileNameWithoutExtension(path);
        fontAsset.ReadFontAssetDefinition();
        AssetDatabase.CreateAsset(fontAsset, path);
        AddSubAssets(fontAsset);
        EditorUtility.SetDirty(fontAsset);
        AssetDatabase.SaveAssets();
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceSynchronousImport);
        AssetDatabase.Refresh();
        Selection.activeObject = fontAsset;

        string message = "已生成 TMP_FontAsset：\n" + path;
        if (!string.IsNullOrEmpty(missingCharacters))
            message += "\n\n字体未覆盖的字符：\n" + missingCharacters;
        EditorUtility.DisplayDialog("TMP Font Converter", message, "确定");
    }

    private static void AddSubAssets(TMP_FontAsset fontAsset)
    {
        if (fontAsset.atlasTextures != null)
        {
            for (int i = 0; i < fontAsset.atlasTextures.Length; i++)
            {
                Texture2D atlas = fontAsset.atlasTextures[i];
                if (atlas == null || AssetDatabase.Contains(atlas)) continue;
                atlas.name = fontAsset.name + " Atlas" + (i == 0 ? string.Empty : " " + i);
                AssetDatabase.AddObjectToAsset(atlas, fontAsset);
            }
        }

        Material material = fontAsset.material;
        if (material != null && !AssetDatabase.Contains(material))
        {
            material.name = fontAsset.name + " Material";
            AssetDatabase.AddObjectToAsset(material, fontAsset);
        }
    }

    private static string RemoveDuplicateCharacters(string value)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        HashSet<char> seen = new HashSet<char>();
        StringBuilder result = new StringBuilder(value.Length);
        for (int i = 0; i < value.Length; i++)
        {
            char c = value[i];
            if (char.IsWhiteSpace(c) || !seen.Add(c)) continue;
            result.Append(c);
        }
        return result.ToString();
    }

    private static void EnsureFolder(string folder)
    {
        folder = folder.Replace("\\", "/").TrimEnd('/');
        if (string.IsNullOrEmpty(folder) || folder == "Assets") return;
        string[] parts = folder.Split('/');
        string current = parts[0];
        for (int i = 1; i < parts.Length; i++)
        {
            string next = current + "/" + parts[i];
            if (!AssetDatabase.IsValidFolder(next))
                AssetDatabase.CreateFolder(current, parts[i]);
            current = next;
        }
    }
}
#endif

