namespace AStarDev.CloudSync.Daemon;

/// <summary>Lets only one of <see cref="PauseSyncHandler"/> and <see cref="ResumeSyncHandler"/> change the pause at a time, so a resume never overtakes a pause that is still stopping crawls.</summary>
internal sealed class SyncPauseGate
{
    /// <summary>Held while the pause is being changed.</summary>
    public SemaphoreSlim Changing { get; } = new(1, 1);
}
