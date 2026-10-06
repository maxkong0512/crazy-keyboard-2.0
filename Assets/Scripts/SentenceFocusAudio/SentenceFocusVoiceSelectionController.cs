using System;
using UnityEngine;

public sealed class SentenceFocusVoiceSelectionController : MonoBehaviour
{
    [SerializeField] private SentenceFocusAudioController audioController;
    [SerializeField] private bool rememberSelection = true;
    private const string PreferencePrefix = "CK2_Voice_";

    public event Action<string> VoiceSelected;
    public string SelectedVoiceId => audioController != null ? audioController.SelectedVoiceId : string.Empty;

    private void Awake()
    {
        if (audioController == null)
        {
            audioController = GetComponent<SentenceFocusAudioController>();
        }
    }

    public void SelectVoice(string voiceId)
    {
        if (audioController == null || string.IsNullOrWhiteSpace(voiceId))
        {
            return;
        }

        if (audioController.SelectVoice(voiceId))
        {
            if (rememberSelection && audioController.ArticleId != null)
            {
                PlayerPrefs.SetString(PreferencePrefix + audioController.ArticleId, voiceId);
                PlayerPrefs.Save();
            }
            VoiceSelected?.Invoke(voiceId);
        }
    }

    public void SelectRememberedOrDefault()
    {
        if (audioController == null || string.IsNullOrEmpty(audioController.ArticleId))
        {
            return;
        }

        string saved = rememberSelection
            ? PlayerPrefs.GetString(PreferencePrefix + audioController.ArticleId, string.Empty)
            : string.Empty;
        SelectVoice(string.IsNullOrEmpty(saved) ? audioController.DefaultVoiceId : saved);
    }
}
