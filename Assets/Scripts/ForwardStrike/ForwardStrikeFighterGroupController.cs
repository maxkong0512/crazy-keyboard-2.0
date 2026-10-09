using UnityEngine;

/// <summary>
/// 统一管理多个 ForwardStrike Fighter。
/// RuntimeCoordinator 只向本组件发送动作，当前角色由本组件转发。
/// </summary>
public sealed class ForwardStrikeFighterGroupController : MonoBehaviour
{
    [Header("角色列表")]
    [SerializeField] private ForwardStrikeFighterController[] fighters;
    [SerializeField, Min(0)] private int currentFighterIndex;
    [SerializeField] private bool autoDiscoverChildFighters = true;
    [SerializeField] private bool hideInactiveFighters = true;

    private bool switchPending;
    private int pendingFighterIndex = -1;

    public int CurrentFighterIndex => currentFighterIndex;
    public int FighterCount => fighters == null ? 0 : fighters.Length;

    public ForwardStrikeFighterController CurrentFighter
    {
        get
        {
            if (fighters == null || fighters.Length == 0)
            {
                return null;
            }

            currentFighterIndex = Mathf.Clamp(currentFighterIndex, 0, fighters.Length - 1);
            return fighters[currentFighterIndex];
        }
    }

    private void Awake()
    {
        DiscoverFightersIfNeeded();
        NormalizeCurrentFighterIndex();
        ApplyInitialVisibility();
    }

    private void Update()
    {
        if (switchPending && CanSwitch)
        {
            int requestedIndex = pendingFighterIndex;
            switchPending = false;
            pendingFighterIndex = -1;
            SwitchTo(requestedIndex);
        }
    }

    private void DiscoverFightersIfNeeded()
    {
        if (!autoDiscoverChildFighters || fighters != null && fighters.Length > 0)
        {
            return;
        }

        fighters = GetComponentsInChildren<ForwardStrikeFighterController>(true);
    }

    private void NormalizeCurrentFighterIndex()
    {
        if (fighters == null || fighters.Length == 0)
        {
            currentFighterIndex = 0;
            return;
        }

        currentFighterIndex = Mathf.Clamp(currentFighterIndex, 0, fighters.Length - 1);
    }

    private void ApplyInitialVisibility()
    {
        if (fighters == null || fighters.Length == 0)
        {
            return;
        }

        for (int i = 0; i < fighters.Length; i++)
        {
            ForwardStrikeFighterController fighter = fighters[i];
            if (fighter == null)
            {
                continue;
            }

            bool shouldBeActive = !hideInactiveFighters || i == currentFighterIndex;
            if (fighter.gameObject.activeSelf != shouldBeActive)
            {
                fighter.gameObject.SetActive(shouldBeActive);
            }
        }

        if (CurrentFighter != null)
        {
            CurrentFighter.ResetToIdle();
        }
    }

    public void BeginContinuousAttack()
    {
        CurrentFighter?.BeginContinuousAttack();
    }

    public void StopAttackAndReturnToIdle()
    {
        CurrentFighter?.StopAttackAndReturnToIdle();
    }

    public void SetOrUpdateDynamicTarget(int sentenceIndex, int articleIndex, float worldX, bool sentenceComplete)
    {
        CurrentFighter?.SetOrUpdateDynamicTarget(sentenceIndex, articleIndex, worldX, sentenceComplete);
    }

    public void ReturnToSpawnPoint()
    {
        CurrentFighter?.ReturnToSpawnPoint();
    }

    public bool CanSwitch
    {
        get
        {
            return CurrentFighter != null &&
                CurrentFighter.State == ForwardStrikeFighterController.ForwardStrikeState.Idle &&
                !CurrentFighter.IsMoving &&
                !CurrentFighter.HasPendingTarget;
        }
    }

    /// <summary>
    /// 给 UI Button 使用：当前 Fighter 非 Idle 时先记录请求，进入 Idle 后自动切换。
    /// </summary>
    public void SwitchToNextFighter()
    {
        if (fighters == null || fighters.Length < 2)
        {
            return;
        }

        int nextIndex = (currentFighterIndex + 1) % fighters.Length;
        if (!CanSwitch)
        {
            switchPending = true;
            pendingFighterIndex = nextIndex;
            Debug.Log("[ForwardStrikeFighterGroupController] 已请求切换，等待当前 Fighter 进入 Idle。", this);
            return;
        }

        SwitchTo(nextIndex);
    }

    public bool SwitchTo(int index)
    {
        if (fighters == null || index < 0 || index >= fighters.Length || index == currentFighterIndex)
        {
            return false;
        }

        if (!CanSwitch)
        {
            switchPending = true;
            pendingFighterIndex = index;
            Debug.Log("[ForwardStrikeFighterGroupController] 已请求切换，等待当前 Fighter 进入 Idle。", this);
            return false;
        }

        ForwardStrikeFighterController oldFighter = CurrentFighter;
        if (oldFighter == null)
        {
            return false;
        }

        ForwardStrikeFighterController nextFighter = fighters[index];
        if (nextFighter == null)
        {
            return false;
        }

        float currentWorldX = oldFighter.WorldPositionX;
        oldFighter.LogPositionDiagnostics("SWITCH_OLD_BEFORE_RESET");
        nextFighter.LogPositionDiagnostics("SWITCH_NEXT_BEFORE_ACTIVATE");
        oldFighter.ResetToIdle();
        if (hideInactiveFighters)
        {
            oldFighter.gameObject.SetActive(false);
        }

        currentFighterIndex = index;
        nextFighter.gameObject.SetActive(true);
        nextFighter.ResetToIdle();
        nextFighter.PlaceAtHorizontalPosition(currentWorldX);
        oldFighter.LogPositionDiagnostics("SWITCH_OLD_AFTER_HIDE");
        nextFighter.LogPositionDiagnostics("SWITCH_NEXT_AFTER_PLACE");

        return true;
    }

    public void ResetCurrentFighterToIdle()
    {
        CurrentFighter?.ResetToIdle();
    }
}
