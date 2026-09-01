using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 已通过文章正文的视觉书写流向。它只影响 ArticleDisplaySession 的屏幕排版，
/// 不改变 ArticleData 的文章索引或 JudgeEngine 的判定结果。
/// </summary>
public enum ArticleTextFlowDirection
{
    LeftToRight,
    RightToLeft,
    TopToBottom
}

/// <summary>
/// 一套可复用的主题资源配置。themeId 是主菜单、GameSessionContext 与打字页面之间传递的唯一标识。
/// 字体、字号与屏幕方向等后续主题字段应统一追加到本类，而不是散落在各页面脚本中。
/// </summary>
[Serializable]
public sealed class ThemeDefinition
{
    [Tooltip("稳定主题标识，例如 theme_ink_landscape；同一 ThemeCatalog 内不可重复。")]
    public string themeId;

    [Tooltip("该主题的背景图片。")]
    public Sprite backgroundSprite;

    [Tooltip("为 null 时清除背景动画控制器；不为 null 时切换为该动画。")]
    public RuntimeAnimatorController backgroundAnimationController;

    [Tooltip("启用时会显示的主题根对象，例如专属粒子、前景或环境对象。")]
    public GameObject themeRoot;

    [Tooltip("是否覆盖背景 Image 的颜色。")]
    public bool overrideBackgroundColor;

    [Tooltip("overrideBackgroundColor 为 true 时使用的背景色。")]
    public Color backgroundColor = Color.white;

    [Header("打字显示区域")]
    [Tooltip("主题用于正文显示的 TMP 字体。未设置时保留页面 TMP Text 组件自身字体。")]
    public TMP_FontAsset typingDisplayFont;

    [Min(1)]
    [Tooltip("主题用于已通过正文显示的字体大小。")]
    public int typingDisplayFontSize = 48;

    [Tooltip("主题用于当前正文和预览文字的颜色。")]
    public Color typingDisplayColor = Color.white;

    [Tooltip("主题用于已经通过验证文字的颜色。")]
    public Color typingDisplayVerifiedColor = Color.green;

    [Tooltip("主题用于已通过正文显示的 TMP 对齐方式。")]
    public TextAlignmentOptions typingDisplayAlignment = TextAlignmentOptions.Center;

    [Min(0.1f)]
    [Tooltip("主题用于已通过正文显示的行距倍率。")]
    public float typingDisplayLineSpacing = 1f;

    [Tooltip("已通过文章正文在屏幕上的文字流向。该设置只影响视觉排版。")]
    public ArticleTextFlowDirection articleTextFlowDirection = ArticleTextFlowDirection.LeftToRight;
}

/// <summary>
/// 全局主题配置表。
/// 
/// 在项目中创建并维护一个 ThemeCatalog.asset；主菜单只传递 themeId，打字页面再从本目录读取对应资源。
/// 本资产不保存当前用户选择，也不直接控制任何页面或 UI。
/// </summary>
[CreateAssetMenu(fileName = "ThemeCatalog", menuName = "Crazy Keyboard/Theme Catalog", order = 0)]
public sealed class ThemeCatalog : ScriptableObject
{
    [SerializeField]
    [Tooltip("全部可用主题。themeId 必须唯一且不可为空。")]
    private List<ThemeDefinition> themes = new List<ThemeDefinition>();

    /// <summary>只读访问主题列表，供主题预览器或管理界面展示。</summary>
    public IReadOnlyList<ThemeDefinition> Themes
    {
        get { return themes; }
    }

    /// <summary>
    /// 以 themeId 查找主题。查找前会去除 ID 两端空白；ID 为空、目录未配置或不存在时返回 false。
    /// </summary>
    public bool TryGetTheme(string themeId, out ThemeDefinition definition)
    {
        definition = null;
        if (string.IsNullOrWhiteSpace(themeId))
        {
            return false;
        }

        string normalizedThemeId = themeId.Trim();
        for (int i = 0; i < themes.Count; i++)
        {
            ThemeDefinition candidate = themes[i];
            if (candidate != null &&
                string.Equals(candidate.themeId, normalizedThemeId, StringComparison.Ordinal))
            {
                definition = candidate;
                return true;
            }
        }

        return false;
    }
}
