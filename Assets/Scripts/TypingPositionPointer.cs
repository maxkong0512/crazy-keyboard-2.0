using UnityEngine;

/// <summary>
/// 当前句显示模式中的输入位置指针。
/// 指针可以位于不同父级下，因此使用世界坐标跟随目标字符槽。
/// </summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(RectTransform))]
public sealed class TypingPositionPointer : MonoBehaviour
{
    [Header("测试目标")]
    [SerializeField] private SentenceCharacterView initialTarget;

    [Header("跟随设置")]
    [SerializeField] private Vector2 positionOffset;
    [SerializeField] private bool followTarget = true;
    [SerializeField] private bool matchTargetSize = true;
    [SerializeField] private float sizePadding = 8f;

    private RectTransform _pointerRectTransform;
    private SentenceCharacterView _target;

    public SentenceCharacterView Target => _target;

    private void Awake()
    {
        _pointerRectTransform = GetComponent<RectTransform>();
    }

    private void Start()
    {
        if (initialTarget != null)
        {
            BindToCharacter(initialTarget);
        }
    }

    private void LateUpdate()
    {
        if (followTarget && _target != null)
        {
            ApplyTargetTransform();
        }
    }

    public void BindToCharacter(SentenceCharacterView character)
    {
        _target = character;
        followTarget = _target != null;

        if (_target != null)
        {
            ApplyTargetTransform();
        }
    }

    public void ClearTarget()
    {
        _target = null;
        followTarget = false;
    }

    public void SetVisible(bool visible)
    {
        gameObject.SetActive(visible);
    }

    private void ApplyTargetTransform()
    {
        if (_pointerRectTransform == null || _target == null || _target.SlotRectTransform == null)
        {
            return;
        }

        RectTransform targetRect = _target.SlotRectTransform;
        Vector3 targetWorldPosition = targetRect.TransformPoint(targetRect.rect.center);
        Vector3 offsetWorld = targetRect.TransformVector(new Vector3(positionOffset.x, positionOffset.y, 0f));

        _pointerRectTransform.position = targetWorldPosition + offsetWorld;
        _pointerRectTransform.rotation = targetRect.rotation;

        if (matchTargetSize)
        {
            Vector3[] worldCorners = new Vector3[4];
            targetRect.GetWorldCorners(worldCorners);
            float worldWidth = Vector3.Distance(worldCorners[0], worldCorners[3]);
            float worldHeight = Vector3.Distance(worldCorners[0], worldCorners[1]);
            Vector3 localScale = _pointerRectTransform.lossyScale;

            float scaleX = Mathf.Approximately(localScale.x, 0f) ? 1f : localScale.x;
            float scaleY = Mathf.Approximately(localScale.y, 0f) ? 1f : localScale.y;

            _pointerRectTransform.sizeDelta = new Vector2(
                worldWidth / scaleX + sizePadding,
                worldHeight / scaleY + sizePadding);
        }
    }
}
