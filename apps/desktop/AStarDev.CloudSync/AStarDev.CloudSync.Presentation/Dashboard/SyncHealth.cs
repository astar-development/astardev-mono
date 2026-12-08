namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>The overall health the Trust Status card reports, from best to worst, then the not-yet-set-up state, then the not-known state.</summary>
internal enum SyncHealth
{
    /// <summary>All selected scopes are synchronised and nothing needs doing.</summary>
    Healthy,

    /// <summary>Sync work is running and on track.</summary>
    Active,

    /// <summary>Sync works but is slower or less complete than normal.</summary>
    Degraded,

    /// <summary>The user has something to resolve, such as a conflict.</summary>
    AttentionRequired,

    /// <summary>Sync has stopped or data may be at risk.</summary>
    Critical,

    /// <summary>No account is connected or no folder is selected, so nothing is syncing yet.</summary>
    SetupRequired,

    /// <summary>The daemon link is down or its first snapshot has not arrived, so the state of sync is not known.</summary>
    Unknown
}
