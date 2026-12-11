using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for file statistics and the image file listing, which the photo manager reads.</summary>
internal sealed class StatisticsRoutes(FileStatisticsQuery fileStatistics, ImageFilesQuery imageFiles) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetFileStatistics, FileStatisticsView>(fileStatistics.HandleAsync);
        server.MapQuery<ListImageFiles, ImageFilePage>(imageFiles.HandleAsync);
    }
}
