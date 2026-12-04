using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for starting a reclassification and following its progress.</summary>
internal sealed class ClassificationReclassifyRoutes(StartReclassifyHandler startReclassify, ReclassifyStatusQuery reclassifyStatus) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapCommand<StartReclassify>(startReclassify.HandleAsync);
        server.MapQuery<GetReclassifyStatus, ReclassifyStatusView>(reclassifyStatus.HandleAsync);
    }
}
