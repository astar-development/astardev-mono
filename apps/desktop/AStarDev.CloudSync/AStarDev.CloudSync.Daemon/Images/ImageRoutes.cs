using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for the file listing, which the photo and file manager reads.</summary>
internal sealed class ImageRoutes(ImageFilesQuery imageFiles) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server) => server.MapQuery<ListImageFiles, ImageFilePage>(imageFiles.HandleAsync);
}
