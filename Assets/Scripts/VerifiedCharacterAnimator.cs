using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;

/// <summary>
/// 监听 ArticleDisplaySession 的 CharacterBecameVerified 事件，
/// 对按 Space 提交且 Judge Engine 验证通过的字符播放显示动画。
/// 验证字符的颜色和可见性由本组件统一控制。
/// </summary>
[RequireComponent(typeof(ArticleDisplaySession))]
public sealed class VerifiedCharacterAnimator : MonoBehaviour
{
    public enum AnimationType
    {
        None,
        FadeIn,
        ScalePop,
        FadeAndScale
    }

    [Header("Animation")]
    [SerializeField] private AnimationType animationType = AnimationType.FadeAndScale;
    [SerializeField, Min(0f)] private float duration = 0.18f;
    [SerializeField, Min(0f)] private float delay = 0f;
    [SerializeField, Min(0.01f)] private float startScale = 0.82f;
    [SerializeField] private bool useUnscaledTime = true;

    private ArticleDisplaySession displaySession;
    private readonly Dictionary<TextMeshProUGUI, Coroutine> activeAnimations =
        new Dictionary<TextMeshProUGUI, Coroutine>();

    private void Awake()
    {
        displaySession = GetComponent<ArticleDisplaySession>();
    }

    private void OnEnable()
    {
        if (displaySession == null)
        {
            displaySession = GetComponent<ArticleDisplaySession>();
        }

        if (displaySession != null)
        {
            displaySession.CharacterBecameVerified += OnCharacterBecameVerified;
            displaySession.LayoutWillRebuild += StopAllAnimations;
        }
    }

    private void OnDisable()
    {
        if (displaySession != null)
        {
            displaySession.CharacterBecameVerified -= OnCharacterBecameVerified;
            displaySession.LayoutWillRebuild -= StopAllAnimations;
        }

        StopAllAnimations();
    }

    private void StopAllAnimations()
    {
        foreach (KeyValuePair<TextMeshProUGUI, Coroutine> item in activeAnimations)
        {
            if (item.Value != null)
            {
                StopCoroutine(item.Value);
            }
        }

        activeAnimations.Clear();
    }

    private void OnCharacterBecameVerified(int articleIndex, TextMeshProUGUI characterView)
    {
        if (characterView == null)
        {
            return;
        }

        if (animationType == AnimationType.None)
        {
            characterView.color = displaySession != null ? displaySession.VerifiedTextColor : characterView.color;
            return;
        }

        Coroutine oldAnimation;
        if (activeAnimations.TryGetValue(characterView, out oldAnimation) && oldAnimation != null)
        {
            StopCoroutine(oldAnimation);
        }

        Coroutine animation = StartCoroutine(PlayAnimation(characterView));
        activeAnimations[characterView] = animation;
    }

    private IEnumerator PlayAnimation(TextMeshProUGUI characterView)
    {
        if (delay > 0f)
        {
            if (useUnscaledTime)
            {
                yield return new WaitForSecondsRealtime(delay);
            }
            else
            {
                yield return new WaitForSeconds(delay);
            }
        }

        if (characterView == null)
        {
            yield break;
        }

        Transform characterTransform = characterView.transform;
        if (characterTransform == null)
        {
            yield break;
        }

        Vector3 finalScale = characterTransform.localScale;
        Color finalColor = displaySession != null ? displaySession.VerifiedTextColor : characterView.color;
        bool animateAlpha = animationType == AnimationType.FadeIn ||
                            animationType == AnimationType.FadeAndScale;
        bool animateScale = animationType == AnimationType.ScalePop ||
                            animationType == AnimationType.FadeAndScale;

        Color startColor = finalColor;
        startColor.a = 0f;
        if (animateAlpha)
        {
            characterView.color = startColor;
        }
        else
        {
            characterView.color = finalColor;
        }

        if (animateScale)
        {
            characterTransform.localScale = finalScale * startScale;
        }

        if (duration <= 0f)
        {
            if (characterView != null) characterView.color = finalColor;
            if (characterTransform != null) characterTransform.localScale = finalScale;
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            if (characterView == null || characterTransform == null)
            {
                yield break;
            }

            elapsed += useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = 1f - Mathf.Pow(1f - t, 3f);

            if (animateAlpha)
            {
                characterView.color = Color.Lerp(startColor, finalColor, eased);
            }

            if (animateScale)
            {
                characterTransform.localScale = Vector3.Lerp(finalScale * startScale, finalScale, eased);
            }

            yield return null;
        }

        if (characterView != null) characterView.color = finalColor;
        if (characterTransform != null) characterTransform.localScale = finalScale;
    }
}
