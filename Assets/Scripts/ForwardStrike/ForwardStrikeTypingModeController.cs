using System;
using UnityEngine;

public enum ForwardStrikeArticlePlayMode
{
    PlaylistLoop = 0,
    SingleArticleLoop = 1,
    PlaylistRandom = 2
}

/// <summary>
/// 控制 ForwardStrike 文章完成后的播放方式，不参与单字判定难度。
/// </summary>
public sealed class ForwardStrikeTypingModeController : MonoBehaviour
{
    [SerializeField] private ForwardStrikeArticleQueueController articleQueueController;
    [SerializeField] private ForwardStrikeArticlePlayMode defaultPlayMode = ForwardStrikeArticlePlayMode.PlaylistLoop;
    [SerializeField] private bool avoidImmediateRandomRepeat = true;

    private ForwardStrikeArticlePlayMode currentPlayMode;
    private bool initialized;

    public event Action<ForwardStrikeArticlePlayMode> PlayModeChanged;
    public ForwardStrikeArticlePlayMode CurrentPlayMode { get { EnsureInitialized(); return currentPlayMode; } }
    public string CurrentPlayModeDisplayName
    {
        get
        {
            switch (CurrentPlayMode)
            {
                case ForwardStrikeArticlePlayMode.SingleArticleLoop: return "单篇循环";
                case ForwardStrikeArticlePlayMode.PlaylistRandom: return "列表随机";
                default: return "列表顺序循环";
            }
        }
    }

    private void Awake()
    {
        FindMissingReferences();
        EnsureInitialized();
    }

    public void CyclePlayMode()
    {
        EnsureInitialized();
        int next = ((int)currentPlayMode + 1) % 3;
        SetPlayMode((ForwardStrikeArticlePlayMode)next);
    }

    public bool SetPlayMode(ForwardStrikeArticlePlayMode mode)
    {
        EnsureInitialized();
        if (currentPlayMode == mode) return false;
        currentPlayMode = mode;
        if (PlayModeChanged != null) PlayModeChanged(currentPlayMode);
        return true;
    }

    public void NotifyArticleCompleted()
    {
        EnsureInitialized();
        if (articleQueueController == null)
        {
            Debug.LogWarning("ForwardStrikeTypingModeController：没有绑定 ForwardStrikeArticleQueueController。", this);
            return;
        }

        switch (CurrentPlayMode)
        {
            case ForwardStrikeArticlePlayMode.SingleArticleLoop:
                articleQueueController.RestartCurrentArticle();
                break;
            case ForwardStrikeArticlePlayMode.PlaylistRandom:
                articleQueueController.MoveToRandomArticle(avoidImmediateRandomRepeat);
                break;
            default:
                articleQueueController.MoveToNextArticle(true);
                break;
        }
    }

    private void EnsureInitialized()
    {
        if (initialized) return;
        initialized = true;
        currentPlayMode = defaultPlayMode;
        FindMissingReferences();
    }

    private void FindMissingReferences()
    {
        if (articleQueueController == null) articleQueueController = FindFirstObjectByType<ForwardStrikeArticleQueueController>();
    }
}
