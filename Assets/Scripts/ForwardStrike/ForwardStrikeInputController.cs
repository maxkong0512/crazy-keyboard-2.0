using System.Text;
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
    private readonly StringBuilder inputBuffer = new StringBuilder();

    public string CurrentInput => inputBuffer.ToString();

    private void Awake()
    {
        if (coordinator == null)
        {
            coordinator = FindFirstObjectByType<ForwardStrikeRuntimeCoordinator>();
        }
    }

    private void Update()
    {
        if (coordinator == null || Keyboard.current == null)
        {
            return;
        }

        if (Keyboard.current.backspaceKey.wasPressedThisFrame)
        {
            if (inputBuffer.Length > 0)
            {
                inputBuffer.Length--;
            }
            return;
        }

        if (Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            string submitted = inputBuffer.ToString();
            inputBuffer.Length = 0;
            coordinator.Submit(submitted);
            return;
        }

        for (int i = 0; i < LetterKeys.Length; i++)
        {
            if (!Keyboard.current[LetterKeys[i]].wasPressedThisFrame)
            {
                continue;
            }

            inputBuffer.Append((char)('a' + i));
            coordinator.NotifyTypingStarted();
            return;
        }
    }
}
