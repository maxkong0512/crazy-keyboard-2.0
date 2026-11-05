using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// 管理文章正文和朗读音频的三篇滚动磁盘缓存。
/// 播放列表仍保留完整文章顺序；本组件只清理窗口外的持久化资源。
/// </summary>
public sealed class ForwardStrikeRollingCacheManager : MonoBehaviour
{
    public const int MaxCachedArticles = 3;

    [SerializeField] private string articleCacheFolderName = "ForwardStrike/articles";
    [SerializeField] private string audioCacheFolderName = "AudioCache";
    [SerializeField] private bool logCleanup = true;

    private readonly HashSet<string> cachedArticleIds = new HashSet<string>(StringComparer.Ordinal);

    public IReadOnlyCollection<string> CachedArticleIds => cachedArticleIds;

    public void SetWindow(IEnumerable<string> articleIds)
    {
        HashSet<string> nextWindow = new HashSet<string>(StringComparer.Ordinal);
        if (articleIds != null)
        {
            foreach (string articleId in articleIds)
            {
                if (!string.IsNullOrWhiteSpace(articleId))
                {
                    nextWindow.Add(articleId);
                }
            }
        }

        if (nextWindow.Count == 0)
        {
            return;
        }

        cachedArticleIds.Clear();
        foreach (string articleId in nextWindow)
        {
            cachedArticleIds.Add(articleId);
        }

        CleanupArticleJsonFiles(nextWindow);
        CleanupAudioDirectories(nextWindow);
    }

    private void CleanupArticleJsonFiles(HashSet<string> keepIds)
    {
        string root = Path.Combine(Application.persistentDataPath, articleCacheFolderName);
        if (!Directory.Exists(root))
        {
            return;
        }

        string[] files = Directory.GetFiles(root, "*.json", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < files.Length; i++)
        {
            string fileName = Path.GetFileNameWithoutExtension(files[i]);
            if (keepIds.Contains(fileName))
            {
                continue;
            }

            TryDeleteFile(files[i], "正文");
        }
    }

    private void CleanupAudioDirectories(HashSet<string> keepIds)
    {
        string root = Path.Combine(Application.persistentDataPath, audioCacheFolderName);
        if (!Directory.Exists(root))
        {
            return;
        }

        string[] directories = Directory.GetDirectories(root, "*", SearchOption.TopDirectoryOnly);
        for (int i = 0; i < directories.Length; i++)
        {
            string articleId = Path.GetFileName(directories[i]);
            if (keepIds.Contains(articleId))
            {
                continue;
            }

            try
            {
                Directory.Delete(directories[i], true);
                if (logCleanup)
                {
                    Debug.Log("[RollingCache] 已删除窗口外音频：" + articleId, this);
                }
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[RollingCache] 删除音频失败：" + directories[i] + "，" + exception.Message, this);
            }
        }
    }

    private void TryDeleteFile(string path, string resourceType)
    {
        try
        {
            File.Delete(path);
            if (logCleanup)
            {
                Debug.Log("[RollingCache] 已删除窗口外" + resourceType + "：" + Path.GetFileName(path), this);
            }
        }
        catch (Exception exception)
        {
            Debug.LogWarning("[RollingCache] 删除" + resourceType + "失败：" + path + "，" + exception.Message, this);
        }
    }
}
