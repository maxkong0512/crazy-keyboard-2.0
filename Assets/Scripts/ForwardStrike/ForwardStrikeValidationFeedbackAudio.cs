using UnityEngine;

/// <summary>
/// 播放按 Space 提交后的验证反馈音效。
/// 只要本次提交至少有一个字符通过并消失，就播放一次反馈音效；含 FUZZY_PASS 时优先播放容错音效。
/// </summary>
[DisallowMultipleComponent]
public sealed class ForwardStrikeValidationFeedbackAudio : MonoBehaviour
{
    [Header("Audio")]
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private AudioClip exactSuccessClip;
    [SerializeField] private AudioClip fuzzySuccessClip;
    [SerializeField, Range(0f, 1f)] private float exactSuccessVolume = 1f;
    [SerializeField, Range(0f, 1f)] private float fuzzySuccessVolume = 1f;
    [SerializeField] private bool soundEnabled = true;
    [SerializeField] private bool logPlayback = true;

    public bool IsSoundEnabled => soundEnabled;

    private void Awake()
    {
        EnsureAudioSource();
    }

    private void OnValidate()
    {
        exactSuccessVolume = Mathf.Clamp01(exactSuccessVolume);
        fuzzySuccessVolume = Mathf.Clamp01(fuzzySuccessVolume);
    }

    public void SetSoundEnabled(bool enabled)
    {
        soundEnabled = enabled;
        if (!soundEnabled && audioSource != null)
        {
            audioSource.Stop();
        }
    }

    public void PlayForResult(JudgeBatchResult result)
    {
        if (!soundEnabled || result == null || result.characterResults == null || result.characterResults.Count == 0)
        {
            return;
        }

        bool hasAcceptedCharacter = false;
        bool hasFuzzyPass = false;
        for (int i = 0; i < result.characterResults.Count; i++)
        {
            JudgeCharacterResult item = result.characterResults[i];
            if (item == null)
            {
                continue;
            }

            if (item.verdict == JudgeVerdict.PASS)
            {
                hasAcceptedCharacter = true;
            }
            else if (item.verdict == JudgeVerdict.FUZZY_PASS)
            {
                hasAcceptedCharacter = true;
                hasFuzzyPass = true;
            }
        }

        if (!hasAcceptedCharacter)
        {
            return;
        }

        AudioClip clip = hasFuzzyPass ? fuzzySuccessClip : exactSuccessClip;
        float volume = hasFuzzyPass ? fuzzySuccessVolume : exactSuccessVolume;
        if (clip == null)
        {
            if (logPlayback)
            {
                Debug.LogWarning(
                    $"[ForwardStrikeValidationAudio] Missing {(hasFuzzyPass ? "fuzzy" : "exact")} success clip.",
                    this);
            }
            return;
        }

        EnsureAudioSource();
        if (audioSource == null)
        {
            return;
        }

        audioSource.PlayOneShot(clip, volume);
        if (logPlayback)
        {
            Debug.Log(
                $"[ForwardStrikeValidationAudio] Played {(hasFuzzyPass ? "FUZZY_PASS" : "PASS")} success audio.",
                this);
        }
    }

    private void EnsureAudioSource()
    {
        if (audioSource != null)
        {
            return;
        }

        audioSource = GetComponent<AudioSource>();
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }

        audioSource.playOnAwake = false;
        audioSource.loop = false;
    }
}
