using UnityEngine;

/// <summary>
/// 按 Animator 当前状态分别控制 Idle、Run、Attack 和 Attack2 的播放速度。
/// 将此组件挂载到拥有 Animator 的 Fighter 模型对象，或其父级对象上。
/// </summary>
public sealed class FighterAnimatorSpeedController : MonoBehaviour
{
    [Header("Animator")]
    [Tooltip("留空时自动从当前对象及子对象查找 Animator。")]
    [SerializeField] private Animator animator;

    [Header("Animation State Names")]
    [SerializeField] private string idleStateName = "Idle";
    [SerializeField] private string runStateName = "Run";
    [SerializeField] private string attackStateName = "Attack";
    [SerializeField] private string attack2StateName = "Attack2";

    [Header("Playback Speeds")]
    [Min(0.01f)]
    [SerializeField] private float idleSpeed = 1f;

    [Min(0.01f)]
    [SerializeField] private float runSpeed = 1f;

    [Min(0.01f)]
    [SerializeField] private float attackSpeed = 1f;

    [Min(0.01f)]
    [SerializeField] private float attack2Speed = 1f;

    [Header("Options")]
    [Tooltip("启用后，每帧根据当前 Animator 状态更新速度。")]
    [SerializeField] private bool updateEveryFrame = true;

    [Tooltip("未匹配到四种状态时使用的速度。通常保持 1。")]
    [Min(0.01f)]
    [SerializeField] private float defaultSpeed = 1f;

    private int idleStateHash;
    private int runStateHash;
    private int attackStateHash;
    private int attack2StateHash;
    private int lastStateHash;
    private float lastAppliedSpeed = -1f;

    public float IdleSpeed => idleSpeed;
    public float RunSpeed => runSpeed;
    public float AttackSpeed => attackSpeed;
    public float Attack2Speed => attack2Speed;

    private void Awake()
    {
        ResolveAnimator();
        RebuildStateHashes();
    }

    private void OnEnable()
    {
        RebuildStateHashes();
        lastStateHash = 0;
        lastAppliedSpeed = -1f;
    }

    private void Update()
    {
        if (updateEveryFrame)
        {
            ApplySpeedForCurrentState();
        }
    }

    private void OnValidate()
    {
        idleSpeed = Mathf.Max(0.01f, idleSpeed);
        runSpeed = Mathf.Max(0.01f, runSpeed);
        attackSpeed = Mathf.Max(0.01f, attackSpeed);
        attack2Speed = Mathf.Max(0.01f, attack2Speed);
        defaultSpeed = Mathf.Max(0.01f, defaultSpeed);
        RebuildStateHashes();
    }

    /// <summary>
    /// 从当前对象及子对象中查找 Animator。
    /// </summary>
    public void ResolveAnimator()
    {
        if (animator == null)
        {
            animator = GetComponent<Animator>();
        }

        if (animator == null)
        {
            animator = GetComponentInChildren<Animator>(true);
        }
    }

    /// <summary>
    /// 立即按照当前 Animator 状态应用一次速度。
    /// </summary>
    public void ApplySpeedForCurrentState()
    {
        if (animator == null)
        {
            ResolveAnimator();
        }

        if (animator == null || !animator.isActiveAndEnabled || animator.layerCount == 0)
        {
            return;
        }

        AnimatorStateInfo stateInfo = animator.GetCurrentAnimatorStateInfo(0);
        int stateHash = stateInfo.shortNameHash;
        float speed = GetSpeedForState(stateHash);

        if (stateHash == lastStateHash && Mathf.Approximately(speed, lastAppliedSpeed))
        {
            return;
        }

        animator.speed = speed;
        lastStateHash = stateHash;
        lastAppliedSpeed = speed;
    }

    /// <summary>
    /// 手动设置四种动画的速度。速度小于等于 0 时会被限制为 0.01。
    /// </summary>
    public void SetSpeeds(float idle, float run, float attack, float attack2)
    {
        idleSpeed = Mathf.Max(0.01f, idle);
        runSpeed = Mathf.Max(0.01f, run);
        attackSpeed = Mathf.Max(0.01f, attack);
        attack2Speed = Mathf.Max(0.01f, attack2);
        lastStateHash = 0;
        lastAppliedSpeed = -1f;
        ApplySpeedForCurrentState();
    }

    private void RebuildStateHashes()
    {
        idleStateHash = GetStateHash(idleStateName);
        runStateHash = GetStateHash(runStateName);
        attackStateHash = GetStateHash(attackStateName);
        attack2StateHash = GetStateHash(attack2StateName);
    }

    private static int GetStateHash(string stateName)
    {
        return string.IsNullOrWhiteSpace(stateName)
            ? 0
            : Animator.StringToHash(stateName);
    }

    private float GetSpeedForState(int stateHash)
    {
        if (stateHash == idleStateHash)
        {
            return idleSpeed;
        }

        if (stateHash == runStateHash)
        {
            return runSpeed;
        }

        if (stateHash == attackStateHash)
        {
            return attackSpeed;
        }

        if (stateHash == attack2StateHash)
        {
            return attack2Speed;
        }

        return defaultSpeed;
    }
}
