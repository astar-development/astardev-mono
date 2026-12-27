using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for the photo and file manager's one-time copy of the terms and tags CloudSync still holds.</summary>
internal sealed class KeptClassificationRoutes(KeptClassificationQuery kept) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetClassificationTerms, ClassificationTermsView>(kept.HandleAsync);
        server.MapQuery<ListUserFileTags, UserFileTagsView>(kept.HandleAsync);
    }
}
