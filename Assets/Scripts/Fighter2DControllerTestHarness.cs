using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Fighter2DCharacterController 的临时键盘测试入口。
///
/// 本脚本不接入 JudgeEngine，也不处理真实文字验证。
/// 测试完成后可以从场景中移除本组件和脚本文件。
/// </summary>
[DisallowMultipleComponent]
public sealed class Fighter2DControllerTestHarness : MonoBehaviour
{
    [Header("测试引用")]
    [Tooltip("拖入场景中的 Fighter2D 根物体。")]
    [SerializeField] private Fighter2DCharacterController fighterController;

    [Tooltip("拖入一个临时目标 Transform。建议放在 Ground 上方、Fighter 右侧。")]
    [SerializeField] private Transform testTargetArea;

    [Header("测试按键")]
    [SerializeField] private Key moveKey = Key.M;
    [SerializeField] private Key singleAttackKey = Key.S;
    [SerializeField] private Key multipleAttackKey = Key.A;
    [SerializeField] private Key returnKey = Key.R;

    [Header("调试显示")]
    [SerializeField] private bool showOnScreenInstructions = true;

    private void Reset()
    {
        fighterController = GetComponent<Fighter2DCharacterController>();
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null)
        {
            return;
        }

        if (keyboard[moveKey].wasPressedThisFrame)
        {
            MoveToTestTarget();
        }

        if (keyboard[singleAttackKey].wasPressedThisFrame)
        {
            ExecuteSingleAttackTest();
        }

        if (keyboard[multipleAttackKey].wasPressedThisFrame)
        {
            ExecuteMultipleAttackTest();
        }

        if (keyboard[returnKey].wasPressedThisFrame)
        {
            ReturnToSpawnPoint();
        }
    }

    private void MoveToTestTarget()
    {
        if (!ValidateReferences())
        {
            return;
        }

        fighterController.MoveToTargetArea(testTargetArea);
    }

    private void ExecuteSingleAttackTest()
    {
        if (!ValidateReferences())
        {
            return;
        }

        Fighter2DCharacterController.Fighter2DHitBatch batch =
            new Fighter2DCharacterController.Fighter2DHitBatch
            {
                targetArea = testTargetArea,
                useMultipleAttack = false
            };

        fighterController.ExecuteHitBatch(batch);
    }

    private void ExecuteMultipleAttackTest()
    {
        if (!ValidateReferences())
        {
            return;
        }

        Fighter2DCharacterController.Fighter2DHitBatch batch =
            new Fighter2DCharacterController.Fighter2DHitBatch
            {
                targetArea = testTargetArea,
                useMultipleAttack = true
            };

        fighterController.ExecuteHitBatch(batch);
    }

    private void ReturnToSpawnPoint()
    {
        if (!ValidateFighterReference())
        {
            return;
        }

        fighterController.ReturnToSpawnPoint();
    }

    private bool ValidateReferences()
    {
        if (!ValidateFighterReference())
        {
            return false;
        }

        if (testTargetArea == null)
        {
            Debug.LogWarning(
                "Fighter2DControllerTestHarness：请先设置 Test Target Area。",
                this);
            return false;
        }

        return true;
    }

    private bool ValidateFighterReference()
    {
        if (fighterController != null)
        {
            return true;
        }

        Debug.LogWarning(
            "Fighter2DControllerTestHarness：请先设置 Fighter Controller。",
            this);
        return false;
    }

    private void OnGUI()
    {
        if (!showOnScreenInstructions)
        {
            return;
        }

        GUI.Box(
            new Rect(20f, 20f, 330f, 125f),
            $"Fighter2D 临时测试\n\n" +
            $"{moveKey}：移动到测试目标\n" +
            $"{singleAttackKey}：单次攻击（Attack2）\n" +
            $"{multipleAttackKey}：多次攻击（Attack）\n" +
            $"{returnKey}：返回 SpawnPoint");
    }
}
