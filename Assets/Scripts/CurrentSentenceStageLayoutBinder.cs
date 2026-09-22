using UnityEngine;

/// <summary>
/// 将 CurrentSentenceLayoutAsset 应用到 CurrentSentenceStage。
/// 当前只负责 Stage 容器布局；字符生成和验证交互继续由其他系统负责。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class CurrentSentenceStageLayoutBinder : MonoBehaviour
{
    [SerializeField] private CurrentSentenceLayoutAsset layout;
    [SerializeField] private bool applyOnAwake = true;

    private RectTransform _stageRectTransform;

    public CurrentSentenceLayoutAsset Layout => layout;

    private void Awake()
    {
        _stageRectTransform = GetComponent<RectTransform>();
        if (applyOnAwake)
        {
            ApplyLayout();
        }
    }

    [ContextMenu("应用当前句 Layout")]
    public void ApplyLayout()
    {
        if (_stageRectTransform == null)
        {
            _stageRectTransform = GetComponent<RectTransform>();
        }

        if (layout == null || _stageRectTransform == null)
        {
            return;
        }

        _stageRectTransform.sizeDelta = layout.ContainerSize;
        _stageRectTransform.anchoredPosition = layout.ContainerAnchoredPosition;
    }

    public void SetLayout(CurrentSentenceLayoutAsset newLayout)
    {
        layout = newLayout;
        ApplyLayout();
    }
}
