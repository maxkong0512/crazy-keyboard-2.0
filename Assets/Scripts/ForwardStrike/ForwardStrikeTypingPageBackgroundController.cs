using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ForwardStrike 页面背景控制器。它只修改目标 Image 的 Sprite，不改变颜色、主题、布局或动画。
/// </summary>
public sealed class ForwardStrikeTypingPageBackgroundController : MonoBehaviour
{
    [SerializeField] private Image backgroundImage;
    [SerializeField] private Sprite[] backgroundSprites;
    [SerializeField] private int initialBackgroundIndex;
    [SerializeField] private bool applyOnStart = true;

    private int currentBackgroundIndex = -1;

    public int CurrentBackgroundIndex { get { return currentBackgroundIndex; } }
    public string CurrentBackgroundId => CurrentBackground == null ? string.Empty : CurrentBackground.name;
    public Sprite CurrentBackground
    {
        get
        {
            return backgroundSprites != null && currentBackgroundIndex >= 0 && currentBackgroundIndex < backgroundSprites.Length
                ? backgroundSprites[currentBackgroundIndex]
                : null;
        }
    }

    private void Awake()
    {
        if (backgroundImage == null) backgroundImage = FindBackgroundImage();
    }

    private void Start()
    {
        if (applyOnStart) ApplyBackground(initialBackgroundIndex);
    }

    public bool ApplyNextBackground()
    {
        if (backgroundSprites == null || backgroundSprites.Length == 0) return false;
        int next = currentBackgroundIndex < 0 ? 0 : (currentBackgroundIndex + 1) % backgroundSprites.Length;
        return ApplyBackground(next);
    }

    public bool ApplyPreviousBackground()
    {
        if (backgroundSprites == null || backgroundSprites.Length == 0) return false;
        int previous = currentBackgroundIndex < 0 ? 0 : (currentBackgroundIndex - 1 + backgroundSprites.Length) % backgroundSprites.Length;
        return ApplyBackground(previous);
    }

    public bool ApplyBackground(int index)
    {
        if (backgroundImage == null) backgroundImage = FindBackgroundImage();
        if (backgroundImage == null || backgroundSprites == null || backgroundSprites.Length == 0) return false;
        if (index < 0 || index >= backgroundSprites.Length || backgroundSprites[index] == null) return false;

        currentBackgroundIndex = index;
        backgroundImage.sprite = backgroundSprites[index];
        return true;
    }

    public bool ApplyBackgroundById(string backgroundId)
    {
        if (string.IsNullOrWhiteSpace(backgroundId) || backgroundSprites == null) return false;
        for (int i = 0; i < backgroundSprites.Length; i++)
        {
            if (backgroundSprites[i] != null && string.Equals(backgroundSprites[i].name, backgroundId, System.StringComparison.OrdinalIgnoreCase))
            {
                return ApplyBackground(i);
            }
        }
        Debug.LogWarning("ForwardStrikeTypingPageBackgroundController：未找到背景 ID：" + backgroundId, this);
        return false;
    }

    private Image FindBackgroundImage()
    {
        Image[] images = FindObjectsByType<Image>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < images.Length; i++)
        {
            if (images[i] != null && images[i].gameObject.name.ToLowerInvariant().Contains("background"))
            {
                return images[i];
            }
        }
        return null;
    }
}
