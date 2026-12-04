using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for finding duplicate files and removing copies.</summary>
internal sealed class DuplicateRoutes(DuplicateGroupsQuery duplicates, RemoveDuplicateCopiesHandler removal) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetDuplicateGroups, DuplicateGroupsView>(duplicates.HandleAsync);
        server.MapQuery<GetDuplicateCopies, DuplicateCopiesView>(duplicates.HandleAsync);
        server.MapCommand<RemoveDuplicateCopies>(removal.HandleAsync);
        server.MapQuery<GetDuplicateRemoval, DuplicateRemovalView>(removal.HandleAsync);
        server.MapQuery<GetDuplicateRemovalSupport, DuplicateRemovalSupportView>(removal.HandleAsync);
    }
}
