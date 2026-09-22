using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class SentenceFocusDustEffectController : MonoBehaviour
{
    [Header("场景物理层")]
    [SerializeField] private RectTransform physicsGround;
    [SerializeField] private RectTransform dustSpawnLayer;
    [SerializeField] private RectTransform physicsCleanupZone;

    [Header("粉尘参数")]
    [SerializeField, Min(1)] private int fragmentCount = 6;
    [SerializeField, Min(0f)] private float effectDuration = 1.1f;
    [SerializeField, Min(0f)] private float gravityScale = 12f;
    [SerializeField, Min(0f)] private float initialScatter = 55f;
    [SerializeField, Min(0f)] private float fragmentSize = 6f;
    [SerializeField, Min(0f)] private float fadeDuration = 0.35f;
    [SerializeField] private Color fragmentColor = Color.white;

    private readonly List<GameObject> _activeFragments = new List<GameObject>();
    private BoxCollider2D _groundCollider;

    private void Awake()
    {
        if (physicsGround != null)
        {
            _groundCollider = physicsGround.GetComponent<BoxCollider2D>();
            if (_groundCollider == null)
            {
                Debug.LogWarning("SentenceFocusDustEffectController：PhysicsGround 缺少 BoxCollider2D。", physicsGround);
            }
        }
        else
        {
            Debug.LogWarning("SentenceFocusDustEffectController：尚未设置 Physics Ground，粉尘不会自动创建平台。", this);
        }

        if (dustSpawnLayer == null)
        {
            Debug.LogWarning("SentenceFocusDustEffectController：尚未设置 Dust Spawn Layer，将暂时使用字符父级。", this);
        }

        if (physicsCleanupZone == null)
        {
            Debug.LogWarning("SentenceFocusDustEffectController：尚未设置 Physics Cleanup Zone。当前版本不会自动清理越界碎片。", this);
        }
    }

    public IEnumerator PlayDustAndWait(RectTransform source)
    {
        if (source == null)
        {
            yield break;
        }

        if (_groundCollider == null && physicsGround != null)
        {
            _groundCollider = physicsGround.GetComponent<BoxCollider2D>();
        }

        RectTransform parent = dustSpawnLayer != null ? dustSpawnLayer : source.parent as RectTransform;
        if (parent == null)
        {
            yield break;
        }

        Vector3 sourceWorld = source.position;
        for (int i = 0; i < Mathf.Max(1, fragmentCount); i++)
        {
            GameObject fragment = new GameObject("DustFragment_" + i, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            fragment.transform.SetParent(parent, false);
            RectTransform rect = fragment.GetComponent<RectTransform>();
            rect.position = sourceWorld;
            rect.sizeDelta = new Vector2(fragmentSize, fragmentSize);
            rect.localScale = Vector3.one;

            Image image = fragment.GetComponent<Image>();
            image.color = fragmentColor;
            image.raycastTarget = false;

            Rigidbody2D body = fragment.AddComponent<Rigidbody2D>();
            body.gravityScale = gravityScale;
            body.bodyType = RigidbodyType2D.Dynamic;
            body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            body.interpolation = RigidbodyInterpolation2D.Interpolate;
            body.linearVelocity = new Vector2(
                Random.Range(-initialScatter, initialScatter),
                Random.Range(initialScatter * 0.35f, initialScatter));
            body.angularVelocity = Random.Range(-360f, 360f);

            BoxCollider2D collider = fragment.AddComponent<BoxCollider2D>();
            collider.size = Vector2.one;
            _activeFragments.Add(fragment);
            StartCoroutine(FadeAndDestroy(fragment, effectDuration));
        }

        yield return new WaitForSeconds(effectDuration);
        CleanupFragments();
    }

    private IEnumerator FadeAndDestroy(GameObject fragment, float lifetime)
    {
        yield return new WaitForSeconds(Mathf.Max(0f, lifetime - fadeDuration));
        if (fragment == null)
        {
            yield break;
        }

        Image image = fragment.GetComponent<Image>();
        if (image == null || fadeDuration <= 0f)
        {
            yield break;
        }

        Color start = image.color;
        float elapsed = 0f;
        while (elapsed < fadeDuration && fragment != null)
        {
            elapsed += Time.deltaTime;
            Color color = start;
            color.a = Mathf.Lerp(start.a, 0f, Mathf.Clamp01(elapsed / fadeDuration));
            image.color = color;
            yield return null;
        }
    }

    private void CleanupFragments()
    {
        for (int i = 0; i < _activeFragments.Count; i++)
        {
            if (_activeFragments[i] != null)
            {
                Destroy(_activeFragments[i]);
            }
        }
        _activeFragments.Clear();
    }
}
