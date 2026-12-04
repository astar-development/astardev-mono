using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes that report live sync progress.</summary>
internal sealed class SyncStatusRoutes(ActivitiesQuery activities, SyncStatusQuery syncStatus, DashboardSnapshotQuery dashboard, QueueQuery queue) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetActivities, ActivitiesView>(activities.HandleAsync);
        server.MapQuery<GetSyncStatus, SyncStatusView>(syncStatus.HandleAsync);
        server.MapQuery<GetDashboardSnapshot, DashboardView>(dashboard.HandleAsync);
        server.MapQuery<GetQueue, QueueView>(queue.HandleAsync);
    }
}
