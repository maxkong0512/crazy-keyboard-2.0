using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class SentenceFocusInputController : MonoBehaviour
{
    private static readonly Key[] LetterKeys =
    {
        Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J,
        Key.K, Key.L, Key.M, Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T,
        Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z
    };

    [SerializeField] private SentenceFocusJudgeController judgeController;
    [SerializeField] private SentenceFocusRuntimeCoordinator runtimeCoordinator;
    [SerializeField] private bool listenOnUpdate = true;

    private readonly StringBuilder _inputBuffer = new StringBuilder();
    private IMECompositionMode _previousImeCompositionMode;
    private bool _imeStateCaptured;
    private bool _attackTriggeredForCurrentInput;

    public string CurrentInput => _inputBuffer.ToString();

    private void Awake()
    {
        if (runtimeCoordinator == null)
        {
            runtimeCoordinator = FindFirstObjectByType<SentenceFocusRuntimeCoordinator>();
        }
    }

    private void OnEnable()
    {
        _previousImeCompositionMode = Input.imeCompositionMode;
        _imeStateCaptured = true;
        Input.imeCompositionMode = IMECompositionMode.Off;
        _inputBuffer.Length = 0;
        _attackTriggeredForCurrentInput = false;
    }

    private void OnDisable()
    {
        if (_imeStateCaptured)
        {
            Input.imeCompositionMode = _previousImeCompositionMode;
            _imeStateCaptured = false;
        }
    }

    private void Update()
    {
        if (!listenOnUpdate || judgeController == null)
        {
            return;
        }

        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard.backspaceKey.wasPressedThisFrame)
        {
            Backspace();
            return;
        }

        if (keyboard.spaceKey.wasPressedThisFrame)
        {
            Submit();
            return;
        }

        for (int i = 0; i < LetterKeys.Length; i++)
        {
            if (keyboard[LetterKeys[i]].wasPressedThisFrame)
            {
                if (_inputBuffer.Length == 0 && !_attackTriggeredForCurrentInput)
                {
                    _attackTriggeredForCurrentInput = runtimeCoordinator != null &&
                        runtimeCoordinator.NotifyTypingStarted();
                }

                _inputBuffer.Append((char)('a' + i));
                SentenceFocusDataFlowLogger.LogInput(
                    "LETTER key=" + (char)('a' + i) + " buffer=" + _inputBuffer);
                return;
            }
        }
    }

    private void Backspace()
    {
        if (_inputBuffer.Length > 0)
        {
            _inputBuffer.Length--;
            SentenceFocusDataFlowLogger.LogInput("BACKSPACE buffer=" + _inputBuffer);
        }
    }

    public void Submit()
    {
        if (_inputBuffer.Length == 0 || judgeController == null)
        {
            return;
        }

        string submittedPinyin = _inputBuffer.ToString();
        SentenceFocusDataFlowLogger.LogInput(
            "SUBMIT pinyin=" + submittedPinyin + " attackAlreadyPlayed=" + _attackTriggeredForCurrentInput);

        if (runtimeCoordinator != null)
        {
            runtimeCoordinator.NotifyTypingSubmitted();
        }

        judgeController.SubmitPinyin(
            submittedPinyin,
            _attackTriggeredForCurrentInput);
        _inputBuffer.Length = 0;
        _attackTriggeredForCurrentInput = false;
        SentenceFocusDataFlowLogger.LogInput("CLEAR_AFTER_SUBMIT buffer=<empty>");
    }

    public void Clear()
    {
        _inputBuffer.Length = 0;
        _attackTriggeredForCurrentInput = false;
    }
}
