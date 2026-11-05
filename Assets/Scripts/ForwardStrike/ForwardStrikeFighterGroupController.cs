using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 统一管理 ForwardStrike Fighter。
/// 默认兼容场景内预置 Fighter；启用本地资源模式后，切换目标只在需要时实例化目标 Prefab。
/// </summary>
public sealed class ForwardStrikeFighterGroupController : MonoBehaviour
{
    public const string BuiltInDefaultFighterId = "Hero_Kiro";

    [Header("场景内角色（兼容模式）")]
    [SerializeField] private ForwardStrikeFighterController[] fighters;
    [SerializeField, Min(0)] private int currentFighterIndex;
    [SerializeField] private bool autoDiscoverChildFighters = true;
    [SerializeField] private bool hideInactiveFighters = true;

    [Header("默认角色")]
    [SerializeField] private string defaultFighterId = BuiltInDefaultFighterId;

    [Header("本地动态加载（开发阶段）")]
    [SerializeField] private bool useLocalRuntimeLoading;
    [SerializeField] private ForwardStrikeLocalFighterResource[] localFighterResources;
    [SerializeField, Min(0f)] private float simulatedLoadDelay = 0.5f;
    [SerializeField] private bool allowEscCancel = true;

    [Header("远程 Addressables（服务器）")]
    [SerializeField] private bool useAddressablesRuntimeLoading;
    [SerializeField] private ForwardStrikeAddressablesFighterService addressablesFighterService;
    [SerializeField] private Transform remoteFighterSpawnPoint;

    private bool switchPending;
    private int pendingFighterIndex = -1;
    private bool isSwitching;
    private Coroutine localSwitchRoutine;
    private int switchRequestVersion;
    private ForwardStrikeFighterController pendingPreviousFighter;
    private int pendingPreviousFighterIndex = -1;
    private ForwardStrikeFighterController[] pendingPreviousFighters;
    private GameObject pendingCreatedFighter;

    public int CurrentFighterIndex => currentFighterIndex;
    public int FighterCount => fighters == null ? 0 : fighters.Length;
    public bool IsSwitching => isSwitching;
    public bool CanCancelSwitch => isSwitching && allowEscCancel && !useAddressablesRuntimeLoading;
    public string CurrentFighterId => CurrentFighter == null ? string.Empty : CurrentFighter.gameObject.name;
    public string DefaultFighterId => string.IsNullOrWhiteSpace(defaultFighterId)
        ? BuiltInDefaultFighterId : defaultFighterId.Trim();

    public ForwardStrikeFighterController CurrentFighter
    {
        get
        {
            if (fighters == null || fighters.Length == 0) return null;
            currentFighterIndex = Mathf.Clamp(currentFighterIndex, 0, fighters.Length - 1);
            return fighters[currentFighterIndex];
        }
    }

    private void Awake()
    {
        DiscoverFightersIfNeeded();
        NormalizeCurrentFighterIndex();
        if (useAddressablesRuntimeLoading && addressablesFighterService == null)
        {
            addressablesFighterService = FindFirstObjectByType<ForwardStrikeAddressablesFighterService>();
            if (addressablesFighterService == null)
                addressablesFighterService = gameObject.AddComponent<ForwardStrikeAddressablesFighterService>();
        }
        ApplyInitialVisibility();
    }

    private void Update()
    {
        if (!useLocalRuntimeLoading && switchPending && CanSwitch)
        {
            int requestedIndex = pendingFighterIndex;
            switchPending = false;
            pendingFighterIndex = -1;
            SwitchTo(requestedIndex);
        }
    }

    private void DiscoverFightersIfNeeded()
    {
        if (!autoDiscoverChildFighters || (fighters != null && fighters.Length > 0)) return;
        fighters = GetComponentsInChildren<ForwardStrikeFighterController>(true);
    }

    private void NormalizeCurrentFighterIndex()
    {
        if (fighters == null || fighters.Length == 0) { currentFighterIndex = 0; return; }
        currentFighterIndex = Mathf.Clamp(currentFighterIndex, 0, fighters.Length - 1);
    }

    private void ApplyInitialVisibility()
    {
        if (fighters == null || fighters.Length == 0) return;
        for (int i = 0; i < fighters.Length; i++)
        {
            ForwardStrikeFighterController fighter = fighters[i];
            if (fighter == null) continue;
            bool shouldBeActive = !hideInactiveFighters || i == currentFighterIndex;
            if (fighter.gameObject.activeSelf != shouldBeActive) fighter.gameObject.SetActive(shouldBeActive);
        }
        CurrentFighter?.ResetToIdle();
    }

    public void BeginContinuousAttack() { if (!isSwitching) CurrentFighter?.BeginContinuousAttack(); }
    public void StopAttackAndReturnToIdle() { CurrentFighter?.StopAttackAndReturnToIdle(); }
    public void SetOrUpdateDynamicTarget(int sentenceIndex, int articleIndex, float worldX, bool sentenceComplete)
    { if (!isSwitching) CurrentFighter?.SetOrUpdateDynamicTarget(sentenceIndex, articleIndex, worldX, sentenceComplete); }
    public void ReturnToSpawnPoint() { if (!isSwitching) CurrentFighter?.ReturnToSpawnPoint(); }

    public bool CanSwitch => !isSwitching && CurrentFighter != null &&
        CurrentFighter.State == ForwardStrikeFighterController.ForwardStrikeState.Idle &&
        !CurrentFighter.IsMoving && !CurrentFighter.HasPendingTarget;

    public bool TryBeginRemoteSwitch()
    {
        if (!useAddressablesRuntimeLoading || !CanSwitch)
            return false;

        isSwitching = true;
        CurrentFighter.ResetToIdle();
        return true;
    }

    public ForwardStrikeFighterController CommitRemoteFighter(
        ForwardStrikeFighterController nextFighter,
        Transform sharedSpawnPoint)
    {
        if (!isSwitching || nextFighter == null)
            return null;

        ForwardStrikeFighterController oldFighter = CurrentFighter;
        float preservedWorldX = oldFighter != null ? oldFighter.WorldPositionX : transform.position.x;
        Transform spawnPoint = sharedSpawnPoint != null ? sharedSpawnPoint : remoteFighterSpawnPoint;
        if (spawnPoint == null && nextFighter.ConfiguredSpawnPoint == null && oldFighter != null)
            spawnPoint = oldFighter.ConfiguredSpawnPoint;

        if (spawnPoint != null)
            nextFighter.ConfigureSpawnPoint(spawnPoint);
        nextFighter.ResetToIdle();
        nextFighter.PlaceAtHorizontalPosition(preservedWorldX);

        if (oldFighter != null)
            oldFighter.gameObject.SetActive(false);
        nextFighter.gameObject.SetActive(true);
        fighters = new[] { nextFighter };
        currentFighterIndex = 0;
        isSwitching = false;
        return oldFighter;
    }

    public void AbortRemoteSwitch()
    {
        if (!isSwitching)
            return;

        isSwitching = false;
        CurrentFighter?.ResetToIdle();
    }

    public void SwitchToNextFighter()
    {
        if (useAddressablesRuntimeLoading)
        {
            if (addressablesFighterService == null)
            {
                Debug.LogWarning("[ForwardStrikeFighterGroupController] 未配置 Addressables Fighter Service。", this);
                return;
            }
            addressablesFighterService.LoadNextFighter(this, remoteFighterSpawnPoint);
            return;
        }

        if (useLocalRuntimeLoading)
        {
            RequestLocalNextFighter();
            return;
        }

        if (fighters == null || fighters.Length < 2) return;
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
        if (useAddressablesRuntimeLoading) return false;
        if (useLocalRuntimeLoading) return RequestLocalFighterByIndex(index);
        if (fighters == null || index < 0 || index >= fighters.Length || index == currentFighterIndex) return false;
        if (!CanSwitch)
        {
            switchPending = true;
            pendingFighterIndex = index;
            return false;
        }
        ForwardStrikeFighterController oldFighter = CurrentFighter;
        ForwardStrikeFighterController nextFighter = fighters[index];
        if (oldFighter == null || nextFighter == null) return false;
        float currentWorldX = oldFighter.WorldPositionX;
        oldFighter.ResetToIdle();
        if (hideInactiveFighters) oldFighter.gameObject.SetActive(false);
        currentFighterIndex = index;
        nextFighter.gameObject.SetActive(true);
        nextFighter.ResetToIdle();
        nextFighter.PlaceAtHorizontalPosition(currentWorldX);
        return true;
    }

    public bool SelectFighterById(string fighterId)
    {
        if (string.IsNullOrWhiteSpace(fighterId)) return false;
        if (useAddressablesRuntimeLoading)
        {
            if (string.Equals(CurrentFighterId, fighterId, StringComparison.OrdinalIgnoreCase))
                return true;
            if (addressablesFighterService == null)
            {
                Debug.LogWarning("[ForwardStrikeFighterGroupController] 未配置 Addressables Fighter Service。", this);
                return false;
            }
            return addressablesFighterService.LoadAndSwitchById(fighterId, this, remoteFighterSpawnPoint);
        }
        if (useLocalRuntimeLoading)
        {
            for (int i = 0; i < LocalResourceCount; i++)
                if (string.Equals(localFighterResources[i].fighterId, fighterId, StringComparison.OrdinalIgnoreCase))
                    return RequestLocalFighterByIndex(i);
            return false;
        }
        if (fighters == null) return false;
        for (int i = 0; i < fighters.Length; i++)
            if (fighters[i] != null && string.Equals(fighters[i].gameObject.name, fighterId, StringComparison.OrdinalIgnoreCase))
                return i == currentFighterIndex || SwitchTo(i);
        return false;
    }

    public void ResetCurrentFighterToIdle() { CurrentFighter?.ResetToIdle(); }
    public void ResetCurrentFighterToSpawnPoint() { CurrentFighter?.ResetToSpawnPointImmediate(); }

    public void SetAttackSoundEnabled(bool enabled)
    {
        ForwardStrikeFighterAttackAudio[] audioComponents = GetComponentsInChildren<ForwardStrikeFighterAttackAudio>(true);
        foreach (ForwardStrikeFighterAttackAudio component in audioComponents)
            if (component != null) component.SetSoundEnabled(enabled);
    }

    public void RememberCurrentFighter()
    {
        if (string.IsNullOrWhiteSpace(CurrentFighterId)) return;
        ForwardStrikeUserProfileStore.Instance?.SetLastFighterId(CurrentFighterId);
    }

    public void CancelPendingSwitch()
    {
        if (!isSwitching || !allowEscCancel || useAddressablesRuntimeLoading) return;
        switchRequestVersion++;
        if (localSwitchRoutine != null) StopCoroutine(localSwitchRoutine);
        localSwitchRoutine = null;
        if (pendingCreatedFighter != null)
        {
            Destroy(pendingCreatedFighter);
            pendingCreatedFighter = null;
        }

        if (pendingPreviousFighter != null)
        {
            currentFighterIndex = pendingPreviousFighterIndex >= 0
                ? pendingPreviousFighterIndex
                : currentFighterIndex;
            pendingPreviousFighter.gameObject.SetActive(true);
            pendingPreviousFighter.ResetToIdle();
            if (pendingPreviousFighters != null && pendingPreviousFighters.Length > 0)
            {
                fighters = pendingPreviousFighters;
                currentFighterIndex = Mathf.Clamp(
                    pendingPreviousFighterIndex, 0, fighters.Length - 1);
            }
        }

        pendingPreviousFighter = null;
        pendingPreviousFighterIndex = -1;
        pendingPreviousFighters = null;
        isSwitching = false;
        Debug.Log("[ForwardStrikeFighterGroupController] 已取消 Fighter 切换，保留当前角色。", this);
        CurrentFighter?.ResetToIdle();
    }

    private int LocalResourceCount => localFighterResources == null ? 0 : localFighterResources.Length;

    private void RequestLocalNextFighter()
    {
        if (LocalResourceCount == 0 || isSwitching) return;
        int next = FindLocalResourceIndex(CurrentFighterId) + 1;
        if (next <= 0 || next >= LocalResourceCount) next = 0;
        RequestLocalFighterByIndex(next);
    }

    private bool RequestLocalFighterByIndex(int resourceIndex)
    {
        if (resourceIndex < 0 || resourceIndex >= LocalResourceCount || isSwitching) return false;
        ForwardStrikeLocalFighterResource resource = localFighterResources[resourceIndex];
        if (resource != null && resource.prefab == null && !string.IsNullOrWhiteSpace(resource.resourcesPath))
        {
            resource.prefab = Resources.Load<GameObject>(resource.resourcesPath.Trim());
        }
        if (resource == null || resource.prefab == null || resource.spawnPoint == null)
        {
            Debug.LogWarning("[ForwardStrikeFighterGroupController] 本地 Fighter 配置不完整，需要 prefab 和 spawnPoint。", this);
            return false;
        }
        if (CurrentFighter != null && string.Equals(CurrentFighterId, resource.fighterId, StringComparison.OrdinalIgnoreCase)) return true;
        localSwitchRoutine = StartCoroutine(LoadLocalFighterRoutine(resource));
        return true;
    }

    private int FindLocalResourceIndex(string fighterId)
    {
        if (string.IsNullOrWhiteSpace(fighterId)) return -1;
        for (int i = 0; i < LocalResourceCount; i++)
        {
            ForwardStrikeLocalFighterResource resource = localFighterResources[i];
            if (resource != null && string.Equals(resource.fighterId, fighterId, StringComparison.OrdinalIgnoreCase)) return i;
        }
        return -1;
    }

    private IEnumerator LoadLocalFighterRoutine(ForwardStrikeLocalFighterResource resource)
    {
        isSwitching = true;
        int requestVersion = ++switchRequestVersion;
        ForwardStrikeFighterController oldFighter = CurrentFighter;
        pendingPreviousFighter = oldFighter;
        pendingPreviousFighterIndex = currentFighterIndex;
        pendingPreviousFighters = fighters;
        float preservedX = oldFighter != null ? oldFighter.WorldPositionX : resource.spawnPoint.position.x;
        oldFighter?.ResetToIdle();

        if (simulatedLoadDelay > 0f)
            yield return new WaitForSecondsRealtime(simulatedLoadDelay);

        if (!isSwitching || requestVersion != switchRequestVersion)
        {
            localSwitchRoutine = null;
            yield break;
        }

        GameObject instance = Instantiate(resource.prefab, transform);
        pendingCreatedFighter = instance;
        instance.name = resource.fighterId;
        instance.SetActive(false);
        ForwardStrikeFighterController nextFighter = instance.GetComponent<ForwardStrikeFighterController>();
        if (nextFighter == null) nextFighter = instance.AddComponent<ForwardStrikeFighterController>();
        nextFighter.ConfigureSpawnPoint(resource.spawnPoint);
        nextFighter.ResetToIdle();
        nextFighter.PlaceAtHorizontalPosition(preservedX);

        if (!isSwitching || requestVersion != switchRequestVersion)
        {
            Destroy(instance);
            pendingCreatedFighter = null;
            localSwitchRoutine = null;
            yield break;
        }

        instance.SetActive(true);

        if (oldFighter != null && hideInactiveFighters) oldFighter.gameObject.SetActive(false);
        fighters = new[] { nextFighter };
        currentFighterIndex = 0;
        pendingPreviousFighter = null;
        pendingPreviousFighterIndex = -1;
        pendingPreviousFighters = null;
        pendingCreatedFighter = null;
        isSwitching = false;
        localSwitchRoutine = null;
        RememberCurrentFighter();
        Debug.Log("[ForwardStrikeFighterGroupController] 本地 Fighter 加载完成：" + resource.fighterId, this);
    }
}
