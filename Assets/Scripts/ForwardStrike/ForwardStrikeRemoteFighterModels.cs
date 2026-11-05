using System;

[Serializable]
public sealed class ForwardStrikeRemoteFighterCatalog
{
    public int schemaVersion = 1;
    public long catalogRevision;
    public string expiresAtUtc = string.Empty;
    public ForwardStrikeRemoteFighterMetadata[] fighters = new ForwardStrikeRemoteFighterMetadata[0];
}

[Serializable]
public sealed class ForwardStrikeRemoteFighterMetadata
{
    public string fighterId = string.Empty;
    public string displayName = string.Empty;
    public int contentVersion;
    public string minimumClientVersion = string.Empty;
    public string addressKey = string.Empty;
    public bool requiresSubscription;
    public bool isEntitled;
    public int sortOrder;
}

public enum ForwardStrikeRemoteFighterLoadStage
{
    RequestingCatalog,
    UpdatingAddressablesCatalog,
    CheckingCache,
    DownloadingDependencies,
    Instantiating,
    Completed,
    Failed
}

public sealed class ForwardStrikeRemoteFighterProgress
{
    public string fighterId;
    public ForwardStrikeRemoteFighterLoadStage stage;
    public float progress;
    public long downloadedBytes;
    public long totalBytes;
    public string message;

    public ForwardStrikeRemoteFighterProgress(
        string fighterId,
        ForwardStrikeRemoteFighterLoadStage stage,
        float progress,
        long downloadedBytes,
        long totalBytes,
        string message)
    {
        this.fighterId = fighterId ?? string.Empty;
        this.stage = stage;
        this.progress = UnityEngine.Mathf.Clamp01(progress);
        this.downloadedBytes = downloadedBytes;
        this.totalBytes = totalBytes;
        this.message = message ?? string.Empty;
    }
}
