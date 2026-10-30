using System;
using UnityEngine;

public sealed class SentenceFocusArticleLoader : MonoBehaviour
{
    [SerializeField] private SentenceFocusArticleData articleData;
    [SerializeField] private SentenceFocusLayoutCatalog layoutCatalog;
    [SerializeField] private SentenceFocusLayoutAsset fallbackLayout;
    [SerializeField] private bool loadOnAwake = true;

    public event Action<SentenceFocusArticleData, SentenceFocusLayoutAsset> ArticleLoaded;

    public SentenceFocusArticleData ArticleData => articleData;
    public SentenceFocusLayoutAsset Layout { get; private set; }

    private void Awake()
    {
        if (loadOnAwake)
        {
            Load();
        }
    }

    public bool Load()
    {
        if (articleData == null)
        {
            Debug.LogWarning("SentenceFocusArticleLoader：没有设置 ArticleData。", this);
            return false;
        }

        Layout = null;
        if (layoutCatalog != null)
        {
            SentenceFocusLayoutAsset resolvedLayout;
            if (layoutCatalog.TryGetLayout(articleData.LayoutId, out resolvedLayout))
            {
                Layout = resolvedLayout;
            }
        }

        if (Layout == null)
        {
            Layout = fallbackLayout;
        }

        if (Layout == null)
        {
            Debug.LogWarning("SentenceFocusArticleLoader：没有找到 layoutId=" + articleData.LayoutId + " 对应的 Layout。", this);
            return false;
        }

        ArticleLoaded?.Invoke(articleData, Layout);
        return true;
    }

    public bool LoadArticle(SentenceFocusArticleData data)
    {
        if (data == null)
        {
            Debug.LogWarning("SentenceFocusArticleLoader：不能加载空的 ArticleData。", this);
            return false;
        }

        articleData = data;
        return Load();
    }
}
