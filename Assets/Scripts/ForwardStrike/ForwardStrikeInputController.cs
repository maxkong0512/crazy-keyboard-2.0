using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class ForwardStrikeInputController : MonoBehaviour
{
    private static readonly Key[] LetterKeys =
    {
        Key.A, Key.B, Key.C, Key.D, Key.E, Key.F, Key.G, Key.H, Key.I, Key.J,
        Key.K, Key.L, Key.M, Key.N, Key.O, Key.P, Key.Q, Key.R, Key.S, Key.T,
        Key.U, Key.V, Key.W, Key.X, Key.Y, Key.Z
    };

    [SerializeField] private ForwardStrikeRuntimeCoordinator coordinator;
    [SerializeField] private TMP_Text inputDisplay;
    [SerializeField] private bool hideDisplayWhenEmpty;
    [SerializeField] private string emptyDisplayText = "";
    private readonly StringBuilder inputBuffer = new StringBuilder();
    private IMECompositionMode previousImeCompositionMode;
    private bool imeStateCaptured;
    private bool inputEnabled = true;

    public string CurrentInput => inputBuffer.ToString();
    public bool IsInputEnabled => inputEnabled;

    public void ClearInput()
    {
        inputBuffer.Length = 0;
        RefreshInputDisplay();
    }

    public void SetInputEnabled(bool enabled)
    {
        inputEnabled = enabled;
        if (!enabled)
        {
            ClearInput();
        }
        else
        {
            RefreshInputDisplay();
        }
    }

    private void OnEnable()
    {
        previousImeCompositionMode = Input.imeCompositionMode;
        imeStateCaptured = true;
        Input.imeCompositionMode = IMECompositionMode.Off;
        inputBuffer.Length = 0;
        inputEnabled = true;
        RefreshInputDisplay();
    }

    private void OnDisable()
    {
        if (imeStateCaptured)
        {
            Input.imeCompositionMode = previousImeCompositionMode;
            imeStateCaptured = false;
        }
    }

    private void Awake()
    {
        if (coordinator == null)
        {
            coordinator = FindFirstObjectByType<ForwardStrikeRuntimeCoordinator>();
        }
    }

    private void Update()
    {
        if (!inputEnabled || coordinator == null || Keyboard.current == null)
        {
            return;
        }

        if (Keyboard.current.backspaceKey.wasPressedThisFrame)
        {
            if (inputBuffer.Length > 0)
            {
                inputBuffer.Length--;
            }
            RefreshInputDisplay();
            return;
        }

        if (Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            string submitted = inputBuffer.ToString();
            ClearInput();
            coordinator.Submit(submitted);
            return;
        }

        bool receivedLetter = false;
        for (int i = 0; i < LetterKeys.Length; i++)
        {
            if (!Keyboard.current[LetterKeys[i]].wasPressedThisFrame)
            {
                continue;
            }

            inputBuffer.Append((char)('a' + i));
            coordinator.NotifyTypingStarted();
            receivedLetter = true;
        }

        if (receivedLetter)
        {
            RefreshInputDisplay();
        }
    }

    private void RefreshInputDisplay()
    {
        if (inputDisplay == null)
        {
            return;
        }

        string currentValue = inputBuffer.ToString();
        inputDisplay.text = hideDisplayWhenEmpty && string.IsNullOrEmpty(currentValue)
            ? emptyDisplayText
            : currentValue;
    }
}
