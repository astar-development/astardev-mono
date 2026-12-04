using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes that start, stop, pause and resume syncing, and stop the daemon.</summary>
internal sealed class SyncControlRoutes(StartSyncHandler startSync, StopSyncHandler stopSync, PauseSyncHandler pauseSync, ResumeSyncHandler resumeSync, StopDaemonHandler stopDaemon) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapCommand<StartSync>(startSync.HandleAsync);
        server.MapCommand<StopSync>(stopSync.HandleAsync);
        server.MapCommand<PauseSync>(pauseSync.HandleAsync);
        server.MapCommand<ResumeSync>(resumeSync.HandleAsync);
        server.MapCommand<StopDaemon>(stopDaemon.HandleAsync);
    }
}
