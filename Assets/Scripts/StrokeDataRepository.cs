using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class StrokeDataRepository : MonoBehaviour
{
    [SerializeField] private TextAsset initialArticleStrokes;
    [SerializeField] private bool loadFromResources = true;
    [SerializeField] private string resourcesRoot = "ArticlePackages";

    private readonly Dictionary<char, StrokeCharacterData> currentCharacters =
        new Dictionary<char, StrokeCharacterData>();

    private GameSessionContext subscribedSession;

    public string CurrentArticleId { get; private set; }

    private void Awake()
    {
        if (initialArticleStrokes != null)
        {
            ReplaceCurrentArticle(initialArticleStrokes, string.Empty);
        }
    }

    private void OnEnable()
    {
        SubscribeToSession();
        LoadCurrentArticleFromSession();
    }

    private void Start()
    {
        SubscribeToSession();
        LoadCurrentArticleFromSession();
    }

    private void OnDisable()
    {
        if (subscribedSession != null)
        {
            subscribedSession.SessionChanged -= OnSessionChanged;
        }

        subscribedSession = null;
    }

    public bool TryGet(char character, out StrokeCharacterData data)
    {
        return currentCharacters.TryGetValue(character, out data);
    }

    public bool LoadCurrentArticleFromSession()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (session == null || session.CurrentSession == null ||
            session.CurrentSession.articleIds == null ||
            session.CurrentSession.articleIds.Count == 0)
        {
            ClearCurrentArticle();
            return false;
        }

        int index = Mathf.Clamp(
            session.CurrentSession.currentArticleIndex,
            0,
            session.CurrentSession.articleIds.Count - 1);
        string articleId = session.CurrentSession.articleIds[index];
        if (string.IsNullOrWhiteSpace(articleId))
        {
            ClearCurrentArticle();
            return false;
        }

        if (!loadFromResources)
        {
            return string.Equals(CurrentArticleId, articleId.Trim(), StringComparison.Ordinal);
        }

        string resourcePath = resourcesRoot.TrimEnd('/') + "/" + articleId.Trim() + "/strokes";
        TextAsset strokesJson = Resources.Load<TextAsset>(resourcePath);
        if (strokesJson == null)
        {
            ClearCurrentArticle();
            Debug.LogWarning("StrokeDataRepository：找不到当前文章的 strokes.json：" + resourcePath, this);
            return false;
        }

        return ReplaceCurrentArticle(strokesJson, articleId);
    }

    public bool ReplaceCurrentArticle(TextAsset strokesJson, string expectedArticleId)
    {
        currentCharacters.Clear();
        CurrentArticleId = string.Empty;

        if (strokesJson == null || string.IsNullOrEmpty(strokesJson.text))
        {
            Debug.LogWarning("StrokeDataRepository：当前文章没有可加载的 strokes.json。", this);
            return false;
        }

        StrokeArticleDocument parsed;
        try
        {
            parsed = JsonUtility.FromJson<StrokeArticleDocument>(strokesJson.text);
        }
        catch (Exception exception)
        {
            Debug.LogError("StrokeDataRepository：解析文章 strokes.json 失败：" +
                           strokesJson.name + "\n" + exception.Message, strokesJson);
            return false;
        }

        if (parsed == null || string.IsNullOrWhiteSpace(parsed.articleId) ||
            parsed.characters == null)
        {
            Debug.LogError("StrokeDataRepository：strokes.json 缺少 articleId 或 characters：" +
                           strokesJson.name, strokesJson);
            return false;
        }

        string actualArticleId = parsed.articleId.Trim();
        if (!string.IsNullOrWhiteSpace(expectedArticleId) &&
            !string.Equals(actualArticleId, expectedArticleId.Trim(), StringComparison.Ordinal))
        {
            Debug.LogError("StrokeDataRepository：文章与 strokes.json 不匹配。期望：" +
                           expectedArticleId + "，实际：" + actualArticleId, strokesJson);
            currentCharacters.Clear();
            return false;
        }

        for (int i = 0; i < parsed.characters.Count; i++)
        {
            StrokeCharacterData data = parsed.characters[i];
            if (data == null || !StrokeCharacterDataUtility.TryGetSingleCharacter(data.character, out char character) ||
                data.strokes == null || data.strokes.Count == 0)
            {
                continue;
            }

            currentCharacters[character] = data;
        }

        CurrentArticleId = actualArticleId;
        return true;
    }

    private void SubscribeToSession()
    {
        GameSessionContext session = GameSessionContext.Instance;
        if (session == subscribedSession)
        {
            return;
        }

        if (subscribedSession != null)
        {
            subscribedSession.SessionChanged -= OnSessionChanged;
        }

        subscribedSession = session;
        if (subscribedSession != null)
        {
            subscribedSession.SessionChanged += OnSessionChanged;
        }
    }

    private void OnSessionChanged()
    {
        LoadCurrentArticleFromSession();
    }

    private void ClearCurrentArticle()
    {
        currentCharacters.Clear();
        CurrentArticleId = string.Empty;
    }
}
