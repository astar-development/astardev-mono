using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for file statistics.</summary>
internal sealed class StatisticsRoutes(FileStatisticsQuery fileStatistics) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server) => server.MapQuery<GetFileStatistics, FileStatisticsView>(fileStatistics.HandleAsync);
}
