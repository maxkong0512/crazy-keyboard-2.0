using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 将服务器用户打字统计显示到 Logout UI。
/// 头像只能由服务器返回的等级自动选择，未提供用户修改入口。
/// </summary>
public sealed class ForwardStrikeUserStatisticsPresenter : MonoBehaviour
{
    [Header("统计文本")]
    [SerializeField] private TMP_Text totalTypedCharactersText;
    [SerializeField] private TMP_Text totalCompletedArticlesText;
    [SerializeField] private TMP_Text levelText;
    [SerializeField] private TMP_Text loadingText;
    [SerializeField] private TMP_Text errorText;

    [Header("头像")]
    [SerializeField] private Image avatarImage;
    [SerializeField] private Sprite level1Avatar;
    [SerializeField] private Sprite level2Avatar;
    [SerializeField] private Sprite level3Avatar;
    [SerializeField] private Sprite level4Avatar;

    private ForwardStrikeUserStatisticsService service;

    private void OnEnable()
    {
        service = ForwardStrikeUserStatisticsService.EnsureInstance();
        service.StatisticsUpdated -= ApplyStatistics;
        service.StatisticsUpdated += ApplyStatistics;
    }

    private void OnDisable()
    {
        if (service != null) service.StatisticsUpdated -= ApplyStatistics;
    }

    public void RefreshFromServer()
    {
        SetLoading(true);
        if (ForwardStrikeUserStatisticsService.LatestStatistics != null)
            ApplyStatistics(ForwardStrikeUserStatisticsService.LatestStatistics);
        service.LoadStatistics((success, data) =>
        {
            SetLoading(false);
            if (!success)
            {
                if (errorText != null) errorText.text = "统计数据暂时无法加载";
                return;
            }
            ApplyStatistics(data);
        });
    }

    private void ApplyStatistics(ForwardStrikeTypingStatisticsData data)
    {
        if (data == null) return;
        SetLoading(false);
        if (errorText != null) errorText.text = string.Empty;
        if (totalTypedCharactersText != null)
            totalTypedCharactersText.text = data.totalTypedCharacters.ToString("N0");
        if (totalCompletedArticlesText != null)
            totalCompletedArticlesText.text = data.totalCompletedArticles.ToString("N0");
        if (levelText != null)
            levelText.text = Mathf.Clamp(data.avatarLevel, 1, 4).ToString();
        if (avatarImage != null) avatarImage.sprite = ResolveAvatar(data.avatarLevel);
    }

    private Sprite ResolveAvatar(int level)
    {
        switch (Mathf.Clamp(level, 1, 4))
        {
            case 1: return level1Avatar;
            case 2: return level2Avatar;
            case 3: return level3Avatar;
            default: return level4Avatar;
        }
    }

    private void SetLoading(bool loading)
    {
        if (loadingText != null) loadingText.gameObject.SetActive(loading);
    }
}
