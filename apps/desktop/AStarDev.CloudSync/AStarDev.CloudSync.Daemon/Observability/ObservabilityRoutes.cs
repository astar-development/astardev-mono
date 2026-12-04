using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for logs, traces, diagnostics and metrics.</summary>
internal sealed class ObservabilityRoutes(LogsQuery logs, TracesQuery traces, DiagnosticsQuery diagnostics, MetricsQuery metrics) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetLogs, LogsView>(logs.HandleAsync);
        server.MapQuery<GetTraces, TracesView>(traces.HandleAsync);
        server.MapQuery<GetDiagnostics, DiagnosticsView>(diagnostics.HandleAsync);
        server.MapQuery<GetMetrics, MetricsView>(metrics.HandleAsync);
    }
}
