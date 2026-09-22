using System;
using UnityEngine;

/// <summary>
/// 第二版游戏会话上下文。
///
/// 用于在菜单场景和打字场景之间传递文集 ID、文章 ID 与用户 ID。
/// 当前版本保留 Inspector 手工测试字段，同时为后续菜单和登录系统接入提供公开接口。
/// </summary>
public sealed class GameSession2 : MonoBehaviour
{
    private static GameSession2 _instance;

    [Header("手工测试输入")]
    [Tooltip("运行游戏时使用的文集 ID。可以直接在 Inspector 中填写。")]
    [SerializeField] private string collectionId = string.Empty;

    [Tooltip("运行游戏时使用的文章 ID。可以直接在 Inspector 中填写。")]
    [SerializeField] private string articleId = string.Empty;

    [Tooltip("运行游戏时使用的用户 ID。测试阶段可以填写 test_user_001。")]
    [SerializeField] private string userId = string.Empty;

    /// <summary>当前场景中唯一有效的 GameSession2。</summary>
    public static GameSession2 Instance
    {
        get { return _instance; }
    }

    /// <summary>当前会话的文集 ID。</summary>
    public string CollectionId
    {
        get { return collectionId; }
    }

    /// <summary>当前会话的文章 ID。</summary>
    public string ArticleId
    {
        get { return articleId; }
    }

    /// <summary>当前会话的用户 ID。</summary>
    public string UserId
    {
        get { return userId; }
    }

    /// <summary>三个核心字段都不为空时为 true。</summary>
    public bool HasValidSession
    {
        get
        {
            return !string.IsNullOrWhiteSpace(collectionId)
                && !string.IsNullOrWhiteSpace(articleId)
                && !string.IsNullOrWhiteSpace(userId);
        }
    }

    /// <summary>
    /// 会话数据发生变化时触发。
    /// 参数顺序：collectionId、articleId、userId。
    /// </summary>
    public event Action<string, string, string> SessionChanged;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        NormalizeValues();
    }

    /// <summary>
    /// 菜单页面确认选择后调用的统一入口。
    /// </summary>
    public void ApplyMenuSelection(string selectedCollectionId, string selectedArticleId, string selectedUserId)
    {
        SetSession(selectedCollectionId, selectedArticleId, selectedUserId);
    }

    /// <summary>
    /// 设置完整会话。菜单、登录模块或服务器返回数据都可以调用此方法。
    /// </summary>
    public void SetSession(string newCollectionId, string newArticleId, string newUserId)
    {
        collectionId = Normalize(newCollectionId);
        articleId = Normalize(newArticleId);
        userId = Normalize(newUserId);
        NotifySessionChanged();
    }

    /// <summary>设置文集 ID，便于后续通过 UnityEvent 或菜单按钮单独接入。</summary>
    public void SetCollectionId(string newCollectionId)
    {
        collectionId = Normalize(newCollectionId);
        NotifySessionChanged();
    }

    /// <summary>设置文章 ID，便于后续通过 UnityEvent 或菜单按钮单独接入。</summary>
    public void SetArticleId(string newArticleId)
    {
        articleId = Normalize(newArticleId);
        NotifySessionChanged();
    }

    /// <summary>设置用户 ID，便于后续通过登录系统单独接入。</summary>
    public void SetUserId(string newUserId)
    {
        userId = Normalize(newUserId);
        NotifySessionChanged();
    }

    /// <summary>清空当前会话。</summary>
    public void ClearSession()
    {
        collectionId = string.Empty;
        articleId = string.Empty;
        userId = string.Empty;
        NotifySessionChanged();
    }

    /// <summary>
    /// 在 Inspector 中修改字段后，可以通过组件右上角菜单手动重新应用测试值。
    /// Awake 时也会自动应用这些字段，因此通常不需要手动调用。
    /// </summary>
    [ContextMenu("应用 Inspector 测试值")]
    public void ApplyInspectorTestValues()
    {
        NormalizeValues();
        NotifySessionChanged();
    }

    private void NormalizeValues()
    {
        collectionId = Normalize(collectionId);
        articleId = Normalize(articleId);
        userId = Normalize(userId);
    }

    private static string Normalize(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }

    private void NotifySessionChanged()
    {
        Action<string, string, string> handler = SessionChanged;
        if (handler != null)
        {
            handler(collectionId, articleId, userId);
        }
    }
}

/// <summary>
/// 菜单或其他系统读取 GameSession2 时可以使用的只读快照。
/// 当前先保留类型，便于后续扩展成绩、时间和来源等会话字段。
/// </summary>
[Serializable]
public sealed class GameSession2Snapshot
{
    public string collectionId;
    public string articleId;
    public string userId;

    public GameSession2Snapshot(string collectionId, string articleId, string userId)
    {
        this.collectionId = collectionId;
        this.articleId = articleId;
        this.userId = userId;
    }
}
