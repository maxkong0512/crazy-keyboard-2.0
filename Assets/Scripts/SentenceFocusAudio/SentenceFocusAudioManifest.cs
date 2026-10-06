using System;

[Serializable]
public sealed class SentenceFocusAudioCatalog
{
    public int schemaVersion = 1;
    public string articleId;
    public string title;
    public string defaultVoiceId;
    public SentenceFocusAudioVoice[] voices;
}

[Serializable]
public sealed class SentenceFocusAudioVoice
{
    public string voiceId;
    public string displayName;
    public string description;
    public string manifestUrl;
    public bool enabled = true;
}

[Serializable]
public sealed class SentenceFocusAudioManifest
{
    public int schemaVersion = 1;
    public string articleId;
    public string voiceId;
    public string audioFormat = "wav";
    public SentenceFocusAudioSentence[] sentences;
}

[Serializable]
public sealed class SentenceFocusAudioSentence
{
    public int sentenceIndex;
    public string audioFile;
    public float durationSeconds;
    public string status;
}
