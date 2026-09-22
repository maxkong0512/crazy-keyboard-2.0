using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 主菜单进入打字页面时传递的本次练习配置。
/// 本对象只保存轻量 ID，不保存文章正文、背景图片、动画控制器等场景资源。
/// </summary>
[Serializable]
public sealed class TypingSessionConfig
{
    public List<string> articleIds = new List<string>();
    public int currentArticleIndex;
    public string sourceType;
    public string sourceId;
    public string themeId;
    public int themeVersion;

    public TypingSessionConfig()
    {
        sourceType = string.Empty;
        sourceId = string.Empty;
        themeId = string.Empty;
        themeVersion = 1;
    }
}

/// <summary>
/// 跨页面的本次练习会话状态。
/// 
/// 主菜单在用户确认进入练习前写入文章 ID 列表和 themeId；打字页面只读取该会话并按需加载自身资源。
/// 本组件不负责文章查询、主题资源加载、页面跳转或 UI 控制。
/// </summary>
public sealed class GameSessionContext : MonoBehaviour
{
    private static GameSessionContext _instance;

    [SerializeField]
    [Tooltip("当前运行期的练习会话。可在 Inspector 预设默认值用于场景调试；正式流程应由主菜单调用 BeginTypingSession。")]
    private TypingSessionConfig currentSession = new TypingSessionConfig();

    /// <summary>当前跨场景会话实例；若启动场景尚未挂载本组件则为 null。</summary>
    public static GameSessionContext Instance
    {
        get { return _instance; }
    }

    /// <summary>当前练习会话，只读暴露；需要修改时请调用 BeginTypingSession 或 SetThemeId。</summary>
    public TypingSessionConfig CurrentSession
    {
        get { return currentSession; }
    }

    /// <summary>打字页面读取的当前主题 ID。未选主题时为空字符串。</summary>
    public string CurrentThemeId
    {
        get { return currentSession != null ? currentSession.themeId : string.Empty; }
    }

    /// <summary>当前会话是否已经包含至少一篇待打文章。</summary>
    public bool HasTypingSession
    {
        get { return currentSession != null && currentSession.articleIds != null && currentSession.articleIds.Count > 0; }
    }

    /// <summary>主题 ID 改变时通知页面应用器或预览模块。</summary>
    public event Action<string> ThemeIdChanged;
    public event Action SessionChanged;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        if (currentSession == null)
        {
            currentSession = new TypingSessionConfig();
        }
    }

    private void OnDestroy()
    {
        if (_instance == this)
        {
            _instance = null;
        }
    }

    /// <summary>
    /// 由主菜单在进入打字页面前调用，原子替换本次练习配置。
    /// 为避免外部随后修改列表影响已开始的练习，文章 ID 列表会复制为会话快照。
    /// </summary>
    public void BeginTypingSession(TypingSessionConfig config)
    {
        currentSession = CloneConfig(config);
        NotifySessionChanged();
        NotifyThemeIdChanged();
    }

    /// <summary>
    /// 由主菜单主题选择器调用。文章待打列表保持不变，只更新本次会话使用的主题 ID。
    /// </summary>
    public void SetThemeId(string themeId)
    {
        if (currentSession == null)
        {
            currentSession = new TypingSessionConfig();
        }

        string normalizedThemeId = themeId == null ? string.Empty : themeId.Trim();
        if (currentSession.themeId == normalizedThemeId)
        {
            return;
        }

        currentSession.themeId = normalizedThemeId;
        NotifyThemeIdChanged();
    }

    /// <summary>更新当前文章索引，并通知所有运行时样式与显示组件。</summary>
    public bool SetCurrentArticleIndex(int index)
    {
        if (currentSession == null || currentSession.articleIds == null || currentSession.articleIds.Count == 0)
        {
            return false;
        }

        int clampedIndex = Math.Max(0, Math.Min(index, currentSession.articleIds.Count - 1));
        if (currentSession.currentArticleIndex == clampedIndex)
        {
            return false;
        }

        currentSession.currentArticleIndex = clampedIndex;
        NotifySessionChanged();
        return true;
    }

    /// <summary>清除本次练习配置。返回主菜单并不需要保留会话时可调用此方法。</summary>
    public void ClearTypingSession()
    {
        currentSession = new TypingSessionConfig();
        NotifySessionChanged();
        NotifyThemeIdChanged();
    }

    private void NotifySessionChanged()
    {
        if (SessionChanged != null)
        {
            SessionChanged();
        }
    }

    private void NotifyThemeIdChanged()
    {
        if (ThemeIdChanged != null)
        {
            ThemeIdChanged(CurrentThemeId);
        }
    }

    private static TypingSessionConfig CloneConfig(TypingSessionConfig source)
    {
        if (source == null)
        {
            return new TypingSessionConfig();
        }

        TypingSessionConfig clone = new TypingSessionConfig();
        clone.articleIds = source.articleIds == null
            ? new List<string>()
            : new List<string>(source.articleIds);
        clone.currentArticleIndex = Math.Max(0, source.currentArticleIndex);
        clone.sourceType = source.sourceType ?? string.Empty;
        clone.sourceId = source.sourceId ?? string.Empty;
        clone.themeId = source.themeId == null ? string.Empty : source.themeId.Trim();
        clone.themeVersion = Math.Max(1, source.themeVersion);
        return clone;
    }
}
