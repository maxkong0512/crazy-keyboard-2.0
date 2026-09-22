using System;
using System.IO;
using UnityEngine;

/// <summary>
/// 统一记录 Crazy Keyboard 的输入/验证流与 Fighter 位置/状态流。
/// 日志同时输出到 Unity Console，并可选写入 persistentDataPath 下的文本文件。
/// </summary>
public sealed class SentenceFocusDataFlowLogger : MonoBehaviour
{
    private static SentenceFocusDataFlowLogger _instance;

    [SerializeField] private bool enableLogging = true;
    [SerializeField] private bool logToConsole = true;
    [SerializeField] private bool writeToFile = true;
    [SerializeField] private bool clearFileOnAwake = true;

    private string _logFilePath;
    private bool _fileInitialized;

    public static SentenceFocusDataFlowLogger Instance => EnsureInstance();
    public string LogFilePath => _logFilePath;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        _logFilePath = Path.Combine(Application.persistentDataPath, "crazy-keyboard-data-flow.log");
        DontDestroyOnLoad(gameObject);

        if (writeToFile)
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logFilePath));
                if (clearFileOnAwake || !File.Exists(_logFilePath))
                {
                    File.WriteAllText(_logFilePath, string.Empty);
                }
                _fileInitialized = true;
            }
            catch (Exception exception)
            {
                Debug.LogWarning("数据流日志文件初始化失败：" + exception.Message, this);
            }
        }

        if (logToConsole)
        {
            Debug.Log("[CK_FLOW][SYSTEM] logFile=" + _logFilePath, this);
        }
    }

    public static void LogInput(string message)
    {
        Write("INPUT", message);
    }

    public static void LogJudge(string message)
    {
        Write("JUDGE", message);
    }

    public static void LogFighter(string message)
    {
        Write("FIGHTER", message);
    }

    public static void LogFlow(string message)
    {
        Write("FLOW", message);
    }

    private static void Write(string channel, string message)
    {
        SentenceFocusDataFlowLogger logger = EnsureInstance();
        logger.WriteInternal(channel, message);
    }

    private void WriteInternal(string channel, string message)
    {
        if (!enableLogging)
        {
            return;
        }

        string line = string.Format(
            "[CK_FLOW][{0}][frame={1}][time={2:F3}] {3}",
            channel,
            Time.frameCount,
            Time.unscaledTime,
            message);

        if (logToConsole)
        {
            Debug.Log(line, this);
        }

        if (!writeToFile)
        {
            return;
        }

        try
        {
            if (!_fileInitialized)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_logFilePath));
                _fileInitialized = true;
            }

            File.AppendAllText(_logFilePath, line + Environment.NewLine);
        }
        catch (Exception exception)
        {
            Debug.LogWarning("数据流日志写入失败：" + exception.Message, this);
            writeToFile = false;
        }
    }

    private static SentenceFocusDataFlowLogger EnsureInstance()
    {
        if (_instance != null)
        {
            return _instance;
        }

        _instance = FindFirstObjectByType<SentenceFocusDataFlowLogger>();
        if (_instance != null)
        {
            return _instance;
        }

        GameObject loggerObject = new GameObject("SentenceFocusDataFlowLogger");
        _instance = loggerObject.AddComponent<SentenceFocusDataFlowLogger>();
        return _instance;
    }
}
