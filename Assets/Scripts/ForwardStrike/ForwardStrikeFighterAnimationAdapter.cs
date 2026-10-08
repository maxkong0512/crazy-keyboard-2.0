using UnityEngine;

/// <summary>
/// 将 ForwardStrike Fighter 状态映射到角色自己的 Animator。
/// 约定参数：Speed(Float)、IsAttacking(Bool)。
/// </summary>
public sealed class ForwardStrikeFighterAnimationAdapter : MonoBehaviour
{
    [SerializeField] private ForwardStrikeFighterController fighter;
    [SerializeField] private Animator animator;
    [SerializeField] private string speedParameter = "Speed";
    [SerializeField] private string attackingParameter = "IsAttacking";
    [SerializeField, Min(0f)] private float movingSpeedValue = 1f;

    private void Reset()
    {
        fighter = GetComponent<ForwardStrikeFighterController>();
        animator = GetComponentInChildren<Animator>();
    }

    private void Awake()
    {
        if (fighter == null)
        {
            fighter = GetComponent<ForwardStrikeFighterController>();
        }
        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>();
        }
    }

    private void OnEnable()
    {
        ApplyState(ForwardStrikeFighterController.ForwardStrikeState.Idle);
    }

    private void Update()
    {
        if (fighter != null)
        {
            ApplyState(fighter.State);
        }
    }

    public void ApplyIdle()
    {
        ApplyState(ForwardStrikeFighterController.ForwardStrikeState.Idle);
    }

    private void ApplyState(ForwardStrikeFighterController.ForwardStrikeState state)
    {
        if (animator == null)
        {
            return;
        }

        bool moving = state == ForwardStrikeFighterController.ForwardStrikeState.MovingToDynamicTarget ||
            state == ForwardStrikeFighterController.ForwardStrikeState.ReturningToSpawnPoint;
        bool attacking = state == ForwardStrikeFighterController.ForwardStrikeState.ContinuousAttacking;

        SetFloatIfPresent(speedParameter, moving ? movingSpeedValue : 0f);
        SetBoolIfPresent(attackingParameter, attacking);
    }

    private void SetFloatIfPresent(string parameterName, float value)
    {
        if (!HasParameter(parameterName, AnimatorControllerParameterType.Float))
        {
            return;
        }

        animator.SetFloat(parameterName, value);
    }

    private void SetBoolIfPresent(string parameterName, bool value)
    {
        if (!HasParameter(parameterName, AnimatorControllerParameterType.Bool))
        {
            return;
        }

        animator.SetBool(parameterName, value);
    }

    private bool HasParameter(string parameterName, AnimatorControllerParameterType type)
    {
        if (animator == null || string.IsNullOrWhiteSpace(parameterName))
        {
            return false;
        }

        AnimatorControllerParameter[] parameters = animator.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            if (parameters[i].name == parameterName && parameters[i].type == type)
            {
                return true;
            }
        }

        return false;
    }
}
