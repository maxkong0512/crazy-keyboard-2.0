using System.Collections.Generic;
using UnityEngine;

[CreateAssetMenu(fileName = "ArticleCollection", menuName = "Crazy Keyboard/Article Collection", order = 2)]
public sealed class ArticleCollectionAsset : ScriptableObject
{
    [Header("基本信息")]
    public string collectionId = string.Empty;
    public string title = string.Empty;
    [TextArea(2, 6)] public string description = string.Empty;

    [Header("卡片展示")]
    public Sprite coverSprite;
    public string category = string.Empty;
    public List<string> tags = new List<string>();
    [Range(1, 5)] public int difficulty = 1;
    public bool showInMenu = true;
    public int sortOrder;
    public string menuDisplayType = "recommended";
    public int menuSlot;

    [Header("集合练习设置")]
    [Range(1, 24)] public int practiceCount = 8;

    [Header("集合内容：顺序即播放顺序")]
    public List<string> articleIds = new List<string>();
}
