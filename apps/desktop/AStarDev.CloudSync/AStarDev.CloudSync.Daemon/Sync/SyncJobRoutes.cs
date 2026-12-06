using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for defining sync jobs and their scopes.</summary>
internal sealed class SyncJobRoutes(
    CreateSyncJobHandler createSyncJob,
    AddSyncScopeHandler addSyncScope,
    SetSyncScopeSelectionHandler setSyncScopeSelection,
    AddLocalFolderScopeHandler addLocalFolderScope,
    RemoveSyncScopeHandler removeSyncScope,
    SyncJobsQuery syncJobs,
    SyncScopesQuery syncScopes) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapCommand<CreateSyncJob>(createSyncJob.HandleAsync);
        server.MapCommand<AddSyncScope>(addSyncScope.HandleAsync);
        server.MapCommand<SetSyncScopeSelection>(setSyncScopeSelection.HandleAsync);
        server.MapCommand<AddLocalFolderScope>(addLocalFolderScope.HandleAsync);
        server.MapCommand<RemoveSyncScope>(removeSyncScope.HandleAsync);
        server.MapQuery<GetSyncJobs, SyncJobsView>(syncJobs.HandleAsync);
        server.MapQuery<GetSyncScopes, SyncScopesView>(syncScopes.HandleAsync);
    }
}
