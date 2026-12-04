using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for finding duplicate files.</summary>
internal sealed class DuplicateRoutes(DuplicateGroupsQuery duplicates) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetDuplicateGroups, DuplicateGroupsView>(duplicates.HandleAsync);
        server.MapQuery<GetDuplicateCopies, DuplicateCopiesView>(duplicates.HandleAsync);
    }
}
