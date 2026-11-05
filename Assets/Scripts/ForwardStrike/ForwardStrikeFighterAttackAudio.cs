using UnityEngine;

/// <summary>
/// 播放当前 Fighter 的攻击音效。
/// 输入音效由每个字母输入独立触发；每个 Fighter 可在 Inspector 中配置自己的 AudioClip、播放次数和延迟。
/// OnAttackImpact 仍由攻击动画事件调用，用于视觉受击反馈。
/// </summary>
[DisallowMultipleComponent]
public sealed class ForwardStrikeFighterAttackAudio : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] attackClips;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [Header("Fixed Playback")]
    [Tooltip("一次字母输入最多连续播放攻击音效的次数。收到新字母时会打断当前播放并重新计数。")]
    [SerializeField, Min(1)] private int attackSoundPlayCount = 1;
    [Tooltip("每次攻击音效播放结束后，距离下一次播放的间隔，单位为秒。")]
    [SerializeField, Min(0f)] private float attackSoundInterval;
    [Tooltip("每个字母输入触发当前 Fighter 音效前的延迟，单位为秒。")]
    [SerializeField, Min(0f)] private float inputSoundDelay;
    [SerializeField] private bool logImpactEvents = true;
    [SerializeField] private bool soundEnabled = true;

    private System.Collections.IEnumerator attackLoopRoutine;
    private System.Collections.IEnumerator delayedAttackRoutine;
    private int attackRequestVersion;

    public bool IsSoundEnabled => soundEnabled;

    public void SetSoundEnabled(bool enabled)
    {
        soundEnabled = enabled;
        if (!soundEnabled && audioSource != null)
        {
            StopAttackSound();
        }
    }

    public void ToggleSound()
    {
        SetSoundEnabled(!soundEnabled);
    }

    private void Awake()
    {
        EnsureAudioSource();
    }

    private void OnValidate()
    {
        volume = Mathf.Clamp01(volume);
    }

    private void OnDisable()
    {
        StopAttackSound();
    }

    /// <summary>保留给旧动画事件或其他外部调用的即时播放入口。</summary>
    public void PlayAttackSound()
    {
        StartAttackSoundLoop(0f);
    }

    /// <summary>
    /// 由每个字母输入调用。新输入会取消旧请求，并从第 1 次重新播放。
    /// </summary>
    public void PlayInputAttackSound()
    {
        StartAttackSoundLoop(inputSoundDelay);
    }

    private void StartAttackSoundLoop(float delay)
    {
        if (!soundEnabled)
        {
            return;
        }

        // 新字母会打断旧播放，并从第 1 次重新计数。
        StopAttackSound();

        EnsureAudioSource();
        if (audioSource == null || attackClips == null || attackClips.Length == 0)
        {
            return;
        }

        if (SelectClip() == null)
        {
            return;
        }

        attackRequestVersion++;
        int requestVersion = attackRequestVersion;
        if (delayedAttackRoutine != null)
        {
            StopCoroutine(delayedAttackRoutine);
            delayedAttackRoutine = null;
        }

        if (delay <= 0f)
        {
            StartAttackSoundLoopNow(requestVersion);
            return;
        }

        delayedAttackRoutine = PlayClipAfterDelay(delay, requestVersion);
        StartCoroutine(delayedAttackRoutine);
    }

    private System.Collections.IEnumerator PlayClipAfterDelay(float delay, int requestVersion)
    {
        yield return new WaitForSeconds(delay);
        delayedAttackRoutine = null;
        if (soundEnabled && requestVersion == attackRequestVersion)
        {
            StartAttackSoundLoopNow(requestVersion);
        }
    }

    private void StartAttackSoundLoopNow(int requestVersion)
    {
        if (!soundEnabled || requestVersion != attackRequestVersion)
        {
            return;
        }

        attackLoopRoutine = AttackSoundLoop(requestVersion);
        StartCoroutine(attackLoopRoutine);
    }

    private System.Collections.IEnumerator AttackSoundLoop(int requestVersion)
    {
        AudioClip clip = SelectClip();
        int playCount = Mathf.Max(1, attackSoundPlayCount);
        for (int i = 0; i < playCount; i++)
        {
            if (!soundEnabled || requestVersion != attackRequestVersion || clip == null)
            {
                break;
            }

            audioSource.pitch = 1f;
            audioSource.PlayOneShot(clip, volume);
            yield return new WaitForSeconds(Mathf.Max(0.01f, clip.length));

            if (i < playCount - 1 && attackSoundInterval > 0f)
            {
                yield return new WaitForSeconds(attackSoundInterval);
            }
        }

        attackLoopRoutine = null;
    }

    private void StopAttackSound()
    {
        attackRequestVersion++;
        if (delayedAttackRoutine != null)
        {
            StopCoroutine(delayedAttackRoutine);
            delayedAttackRoutine = null;
        }
        if (attackLoopRoutine != null)
        {
            StopCoroutine(attackLoopRoutine);
            attackLoopRoutine = null;
        }
        if (audioSource != null)
        {
            audioSource.Stop();
        }
    }

    /// <summary>
    /// 由攻击动画的挥击帧调用。攻击只产生视觉受击反馈，不改变验证结果或文字状态。
    /// </summary>
    public void OnAttackImpact()
    {
        if (logImpactEvents)
        {
            Debug.Log($"[ForwardStrikeImpact] EVENT fighter={name}", this);
        }

        ForwardStrikeSentenceController sentenceController =
            FindFirstObjectByType<ForwardStrikeSentenceController>();
        if (sentenceController != null)
        {
            ForwardStrikeFighterController fighterController =
                GetComponentInParent<ForwardStrikeFighterController>();
            float fighterWorldX = fighterController != null
                ? fighterController.transform.position.x
                : transform.position.x;
            sentenceController.PlayAttackImpact(fighterController, fighterWorldX);
        }
        else if (logImpactEvents)
        {
            Debug.LogWarning("[ForwardStrikeImpact] No ForwardStrikeSentenceController found.", this);
        }
    }

    private AudioClip SelectClip()
    {
        for (int i = 0; i < attackClips.Length; i++)
        {
            if (attackClips[i] != null)
            {
                return attackClips[i];
            }
        }
        return null;
    }

    private void EnsureAudioSource()
    {
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }

        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }

        audioSource.playOnAwake = false;
        audioSource.loop = false;
        audioSource.spatialBlend = 0f;
    }
}
