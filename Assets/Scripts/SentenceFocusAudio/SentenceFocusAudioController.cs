using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

public enum SentenceFocusAudioSourceMode
{
    ProjectLocal,
    Server
}

public sealed class SentenceFocusAudioController : MonoBehaviour
{
    public event Action<string, int> SentencePlaybackCompleted;

    [Header("音频来源")]
    [SerializeField] private SentenceFocusAudioSourceMode audioSourceMode = SentenceFocusAudioSourceMode.ProjectLocal;
    [Tooltip("StreamingAssets 下的相对目录，例如 ArticleAudio。")]
    [SerializeField] private string localAudioRoot = "ArticleAudio";
    [Tooltip("Server 模式下的音频根 URL。")]
    [SerializeField] private string audioBaseUrl;

    [Header("资源")]
    [SerializeField] private SentenceFocusArticleLoader articleLoader;
    [SerializeField] private AudioSource audioSource;
    [SerializeField] private bool audioEnabled = true;
    [SerializeField] private bool loadCatalogOnArticleLoaded = true;

    [Header("播放")]
    [SerializeField] private string selectedVoiceId;
    [SerializeField] private bool allowVoiceChangeDuringPlaying;
    [SerializeField] private bool retryDownloadOnce = true;
    [SerializeField] private string cacheFolderName = "AudioCache";

    private SentenceFocusAudioCatalog _catalog;
    private SentenceFocusAudioManifest _manifest;
    private string _articleId;
    private readonly Queue<int> _pendingSentences = new Queue<int>();
    private readonly HashSet<int> _queuedSentences = new HashSet<int>();
    private readonly HashSet<int> _playedSentences = new HashSet<int>();
    private Coroutine _catalogCoroutine;
    private Coroutine _playbackCoroutine;
    private bool _playbackPaused;

    public string ArticleId => _articleId;
    public string SelectedVoiceId => selectedVoiceId;
    public bool IsAudioEnabled => audioEnabled;
    public bool IsReadyForPlayback => audioEnabled &&
        !string.IsNullOrEmpty(_articleId) &&
        _catalog != null &&
        !string.IsNullOrEmpty(selectedVoiceId) &&
        _manifest != null;
    public string DefaultVoiceId => _catalog != null && !string.IsNullOrEmpty(_catalog.defaultVoiceId)
        ? _catalog.defaultVoiceId : string.Empty;
    public SentenceFocusAudioVoice[] AvailableVoices => _catalog != null ? _catalog.voices : null;

    public bool IsSentencePlaybackCompleted(int sentenceIndex)
    {
        return _playedSentences.Contains(sentenceIndex);
    }

    private void Awake()
    {
        if (articleLoader == null)
        {
            articleLoader = FindFirstObjectByType<SentenceFocusArticleLoader>();
        }
        if (audioSource == null)
        {
            audioSource = GetComponent<AudioSource>();
        }
        if (audioSource == null)
        {
            audioSource = gameObject.AddComponent<AudioSource>();
        }
        audioSource.playOnAwake = false;
    }

    private void OnEnable()
    {
        if (articleLoader != null)
        {
            articleLoader.ArticleLoaded += HandleArticleLoaded;
        }
    }

    private void OnDisable()
    {
        if (articleLoader != null)
        {
            articleLoader.ArticleLoaded -= HandleArticleLoaded;
        }
        StopAudioAndClearQueue();
    }

    private void Start()
    {
        // ArticleLoader 可能在本组件订阅事件前已经完成 Awake/Load，
        // 因此补一次当前文章初始化，避免漏掉首篇文章的 manifest 加载。
        if (articleLoader != null && articleLoader.ArticleData != null && string.IsNullOrEmpty(_articleId))
        {
            HandleArticleLoaded(articleLoader.ArticleData, articleLoader.Layout);
        }
    }

    private void HandleArticleLoaded(SentenceFocusArticleData article, SentenceFocusLayoutAsset layout)
    {
        ResetForArticle(article);
        bool sourceReady = audioSourceMode == SentenceFocusAudioSourceMode.ProjectLocal ||
            !string.IsNullOrWhiteSpace(audioBaseUrl);
        if (loadCatalogOnArticleLoaded && audioEnabled && sourceReady)
        {
            if (_catalogCoroutine != null)
            {
                StopCoroutine(_catalogCoroutine);
            }
            _catalogCoroutine = StartCoroutine(LoadCatalog());
        }
    }

    public void ResetForArticle(SentenceFocusArticleData article)
    {
        StopAudioAndClearQueue();
        _catalog = null;
        _manifest = null;
        _articleId = article != null ? article.ArticleId : string.Empty;
        selectedVoiceId = string.Empty;
    }

    public void SetAudioEnabled(bool enabled)
    {
        if (audioEnabled == enabled)
        {
            return;
        }

        audioEnabled = enabled;
        if (!audioEnabled)
        {
            StopAudioAndClearQueue();
        }
    }

    public void ToggleAudio()
    {
        SetAudioEnabled(!audioEnabled);
    }

    public bool SelectVoice(string voiceId)
    {
        if (string.IsNullOrWhiteSpace(voiceId) || _catalog == null ||
            (!_catalogVoiceExists(voiceId)))
        {
            return false;
        }
        if (!allowVoiceChangeDuringPlaying && audioSource != null && audioSource.isPlaying)
        {
            Debug.LogWarning("SentenceFocusAudioController：播放期间不允许切换配音。", this);
            return false;
        }

        selectedVoiceId = voiceId;
        _manifest = null;
        if (_catalogCoroutine != null)
        {
            StopCoroutine(_catalogCoroutine);
        }
        _catalogCoroutine = StartCoroutine(LoadVoiceManifest(voiceId));
        return true;
    }

    public void EnqueueSentence(int sentenceIndex)
    {
        if (!audioEnabled || sentenceIndex < 0 || string.IsNullOrEmpty(_articleId))
        {
            return;
        }
        if (_playedSentences.Contains(sentenceIndex) || !_queuedSentences.Add(sentenceIndex))
        {
            return;
        }

        _pendingSentences.Enqueue(sentenceIndex);
        SentenceFocusDataFlowLogger.LogFlow("AUDIO_ENQUEUE article=" + _articleId +
            " voice=" + selectedVoiceId + " sentence=" + sentenceIndex);
        if (_playbackCoroutine == null)
        {
            _playbackCoroutine = StartCoroutine(ProcessQueue());
        }
    }

    private IEnumerator ProcessQueue()
    {
        while (_pendingSentences.Count > 0)
        {
            int sentenceIndex = _pendingSentences.Dequeue();
            _queuedSentences.Remove(sentenceIndex);
            if (_playedSentences.Contains(sentenceIndex))
            {
                continue;
            }

            AudioClip clip = null;
            yield return LoadSentenceClip(sentenceIndex, clipResult => clip = clipResult);
            if (clip == null)
            {
                SentenceFocusDataFlowLogger.LogFlow("AUDIO_SKIP sentence=" + sentenceIndex + " reason=missing");
                _playedSentences.Add(sentenceIndex);
                SentencePlaybackCompleted?.Invoke(_articleId, sentenceIndex);
                continue;
            }

            audioSource.clip = clip;
            while (_playbackPaused)
            {
                yield return null;
            }
            audioSource.Play();
            SentenceFocusDataFlowLogger.LogFlow("AUDIO_PLAY voice=" + selectedVoiceId + " sentence=" + sentenceIndex);
            while (_playbackPaused || audioSource != null && audioSource.isPlaying)
            {
                yield return null;
            }
            _playedSentences.Add(sentenceIndex);
            SentencePlaybackCompleted?.Invoke(_articleId, sentenceIndex);
            Destroy(clip);
            audioSource.clip = null;
        }
        _playbackCoroutine = null;
    }

    private IEnumerator LoadCatalog()
    {
        string url = BuildContentUrl("audio/catalog");
        yield return GetJson(url, json =>
        {
            _catalog = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<SentenceFocusAudioCatalog>(json);
            if (_catalog == null || _catalog.voices == null)
            {
                Debug.LogWarning("SentenceFocusAudioController：无法读取配音目录 " + url, this);
                return;
            }
            if (string.IsNullOrEmpty(selectedVoiceId))
            {
                selectedVoiceId = DefaultVoiceId;
            }
            if (!string.IsNullOrEmpty(selectedVoiceId))
            {
                _catalogCoroutine = StartCoroutine(LoadVoiceManifest(selectedVoiceId));
            }
        });
        _catalogCoroutine = null;
    }

    private IEnumerator LoadVoiceManifest(string voiceId)
    {
        SentenceFocusAudioVoice voice = FindVoice(voiceId);
        if (voice == null || !voice.enabled)
        {
            Debug.LogWarning("SentenceFocusAudioController：配音不可用 " + voiceId, this);
            yield break;
        }
        string manifestPath = string.IsNullOrEmpty(voice.manifestUrl)
            ? voiceId + "/manifest.json" : voice.manifestUrl;
        string url = BuildContentUrl("audio/" + voiceId + "/manifest");
        yield return GetJson(url, json =>
        {
            _manifest = string.IsNullOrEmpty(json) ? null : JsonUtility.FromJson<SentenceFocusAudioManifest>(json);
            if (_manifest == null)
            {
                Debug.LogWarning("SentenceFocusAudioController：无法读取配音 manifest " + url, this);
            }
        });
        _catalogCoroutine = null;
    }

    private IEnumerator LoadSentenceClip(int sentenceIndex, Action<AudioClip> completed)
    {
        completed(null);
        if (_manifest == null || _manifest.sentences == null)
        {
            if (!string.IsNullOrEmpty(selectedVoiceId))
            {
                yield return LoadVoiceManifest(selectedVoiceId);
            }
        }
        SentenceFocusAudioSentence entry = FindSentence(sentenceIndex);
        if (entry == null || string.IsNullOrEmpty(entry.audioFile))
        {
            yield break;
        }

        string cachePath = GetCachePath(entry.audioFile);
        string url = BuildContentUrl("audio/" + selectedVoiceId + "/" + entry.audioFile);
        AudioType audioType = GetAudioType(_manifest.audioFormat);
        AudioClip clip = null;
        if (File.Exists(cachePath))
        {
            yield return LoadClipFromFile(cachePath, audioType, clipResult => clip = clipResult);
        }
        else
        {
            yield return DownloadClip(url, cachePath, audioType, clipResult => clip = clipResult);
            if (clip == null && retryDownloadOnce)
            {
                yield return DownloadClip(url, cachePath, audioType, clipResult => clip = clipResult);
            }
        }
        completed(clip);
    }

    private IEnumerator GetJson(string url, Action<string> completed)
    {
        using (UnityWebRequest request = UnityWebRequest.Get(url))
        {
            ApplyAuthorization(request);
            yield return request.SendWebRequest();
            if (IsSubscriptionRejected(request))
            {
                ForwardStrikeAuthSessionStore.HandleSubscriptionRejected("朗读音频目录");
                completed(null);
                yield break;
            }
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("SentenceFocusAudioController：请求失败 " + url + " error=" + request.error, this);
                completed(null);
            }
            else
            {
                completed(request.downloadHandler.text);
            }
        }
    }

    private IEnumerator DownloadClip(string url, string cachePath, AudioType audioType, Action<AudioClip> completed)
    {
        completed(null);
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(url, audioType))
        {
            ApplyAuthorization(request);
            yield return request.SendWebRequest();
            if (IsSubscriptionRejected(request))
            {
                ForwardStrikeAuthSessionStore.HandleSubscriptionRejected("朗读单句音频");
                yield break;
            }
            if (request.result != UnityWebRequest.Result.Success)
            {
                Debug.LogWarning("SentenceFocusAudioController：音频下载失败 " + url + " error=" + request.error, this);
                yield break;
            }
            byte[] data = request.downloadHandler.data;
            if (data == null || data.Length == 0)
            {
                yield break;
            }
            string directory = Path.GetDirectoryName(cachePath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }
            File.WriteAllBytes(cachePath, data);
            completed(DownloadHandlerAudioClip.GetContent(request));
        }
    }

    private IEnumerator LoadClipFromFile(string path, AudioType audioType, Action<AudioClip> completed)
    {
        string url = "file://" + path.Replace("\\", "/");
        using (UnityWebRequest request = UnityWebRequestMultimedia.GetAudioClip(url, audioType))
        {
            yield return request.SendWebRequest();
            completed(request.result == UnityWebRequest.Result.Success
                ? DownloadHandlerAudioClip.GetContent(request) : null);
        }
    }

    private SentenceFocusAudioSentence FindSentence(int sentenceIndex)
    {
        if (_manifest == null || _manifest.sentences == null)
        {
            return null;
        }
        for (int i = 0; i < _manifest.sentences.Length; i++)
        {
            if (_manifest.sentences[i] != null && _manifest.sentences[i].sentenceIndex == sentenceIndex)
            {
                return _manifest.sentences[i];
            }
        }
        return null;
    }

    private SentenceFocusAudioVoice FindVoice(string voiceId)
    {
        if (_catalog == null || _catalog.voices == null)
        {
            return null;
        }
        for (int i = 0; i < _catalog.voices.Length; i++)
        {
            if (_catalog.voices[i] != null && _catalog.voices[i].voiceId == voiceId)
            {
                return _catalog.voices[i];
            }
        }
        return null;
    }

    private bool _catalogVoiceExists(string voiceId)
    {
        return FindVoice(voiceId) != null;
    }

    private string GetCachePath(string fileName)
    {
        return Path.Combine(Application.persistentDataPath, cacheFolderName, _articleId, selectedVoiceId, fileName);
    }

    private static string JoinUrl(string root, string relative)
    {
        return root.TrimEnd('/') + "/" + relative.TrimStart('/');
    }

    private string BuildContentUrl(string relative)
    {
        if (audioSourceMode == SentenceFocusAudioSourceMode.Server)
        {
            return JoinUrl(audioBaseUrl, _articleId + "/" + relative);
        }

        string localRelative = relative;
        if (string.Equals(relative, "audio/catalog", StringComparison.OrdinalIgnoreCase))
            localRelative = _articleId + "/audio-catalog.json";
        else if (relative.StartsWith("audio/", StringComparison.OrdinalIgnoreCase))
            localRelative = _articleId + "/" + relative.Substring("audio/".Length);
        string root = Application.streamingAssetsPath.TrimEnd('/', '\\') + "/" +
            localAudioRoot.Trim('/', '\\');
        string path = JoinUrl(root, localRelative);
        if (path.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("https://", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("jar:", StringComparison.OrdinalIgnoreCase) ||
            path.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }
        return "file://" + path;
    }

    private static void ApplyAuthorization(UnityWebRequest request)
    {
        string token = ForwardStrikeAuthSessionStore.AccessToken;
        if (request != null && !string.IsNullOrWhiteSpace(token))
            request.SetRequestHeader("Authorization", "Bearer " + token);
    }

    private static bool IsSubscriptionRejected(UnityWebRequest request)
    {
        return request != null && request.responseCode == 403 &&
            !string.IsNullOrWhiteSpace(request.downloadHandler?.text) &&
            request.downloadHandler.text.IndexOf("subscription_required", StringComparison.OrdinalIgnoreCase) >= 0;
    }

    private static AudioType GetAudioType(string format)
    {
        if (string.Equals(format, "mp3", StringComparison.OrdinalIgnoreCase))
        {
            return AudioType.MPEG;
        }
        if (string.Equals(format, "ogg", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(format, "ogg_opus", StringComparison.OrdinalIgnoreCase))
        {
            return AudioType.OGGVORBIS;
        }
        return AudioType.WAV;
    }

    public void StopAudioAndClearQueue()
    {
        // 清理音频时保留当前暂停状态。文章在 ControlBoard 暂停期间切换时，
        // 新文章的开场音频必须等 ResumeAudio()（Esc）后才能开始播放。
        if (_playbackCoroutine != null)
        {
            StopCoroutine(_playbackCoroutine);
            _playbackCoroutine = null;
        }
        _pendingSentences.Clear();
        _queuedSentences.Clear();
        _playedSentences.Clear();
        if (audioSource != null)
        {
            audioSource.Stop();
            audioSource.clip = null;
        }
    }

    public void PauseAudio()
    {
        if (!audioEnabled)
        {
            return;
        }

        _playbackPaused = true;
        if (audioSource != null && audioSource.isPlaying)
        {
            audioSource.Pause();
        }
    }

    public void ResumeAudio()
    {
        if (!_playbackPaused)
        {
            return;
        }

        _playbackPaused = false;
        if (audioSource != null && audioSource.clip != null)
        {
            audioSource.UnPause();
        }
        else if (_playbackCoroutine == null && _pendingSentences.Count > 0)
        {
            _playbackCoroutine = StartCoroutine(ProcessQueue());
        }
    }
}
