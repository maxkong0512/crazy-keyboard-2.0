using UnityEngine;

/// <summary>
/// 播放当前 Fighter 的攻击音效。
/// 由攻击动画事件调用 PlayAttackSound，因此声音与挥击帧同步；
/// 每个 Fighter 可在 Inspector 中配置不同的 AudioClip。
/// </summary>
[DisallowMultipleComponent]
public sealed class ForwardStrikeFighterAttackAudio : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip[] attackClips;
    [SerializeField, Range(0f, 1f)] private float volume = 1f;
    [SerializeField] private bool randomizeClip = true;
    [SerializeField, Range(0.8f, 1.2f)] private float minPitch = 1f;
    [SerializeField, Range(0.8f, 1.2f)] private float maxPitch = 1f;

    private void Awake()
    {
        EnsureAudioSource();
        NormalizePitchRange();
    }

    private void OnValidate()
    {
        volume = Mathf.Clamp01(volume);
        NormalizePitchRange();
    }

    /// <summary>
    /// 由攻击 Animation Event 调用。
    /// </summary>
    public void PlayAttackSound()
    {
        EnsureAudioSource();
        if (audioSource == null || attackClips == null || attackClips.Length == 0)
        {
            return;
        }

        AudioClip clip = SelectClip();
        if (clip == null)
        {
            return;
        }

        audioSource.pitch = Random.Range(minPitch, maxPitch);
        audioSource.PlayOneShot(clip, volume);
    }

    private AudioClip SelectClip()
    {
        if (!randomizeClip)
        {
            return attackClips[0];
        }

        int validCount = 0;
        for (int i = 0; i < attackClips.Length; i++)
        {
            if (attackClips[i] != null)
            {
                validCount++;
            }
        }

        if (validCount == 0)
        {
            return null;
        }

        int target = Random.Range(0, validCount);
        for (int i = 0; i < attackClips.Length; i++)
        {
            if (attackClips[i] == null)
            {
                continue;
            }

            if (target-- == 0)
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

    private void NormalizePitchRange()
    {
        minPitch = Mathf.Clamp(minPitch, 0.8f, 1.2f);
        maxPitch = Mathf.Clamp(maxPitch, 0.8f, 1.2f);
        if (maxPitch < minPitch)
        {
            float temp = minPitch;
            minPitch = maxPitch;
            maxPitch = temp;
        }
    }
}
