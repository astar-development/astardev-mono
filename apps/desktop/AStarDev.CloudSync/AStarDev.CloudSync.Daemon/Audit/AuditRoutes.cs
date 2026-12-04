using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for history, the audit journal and their exports.</summary>
internal sealed class AuditRoutes(HistoryQuery history, AuditQuery audit, ExportQuery export) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<GetHistory, HistoryView>(history.HandleAsync);
        server.MapQuery<GetAudit, AuditView>(audit.HandleAsync);
        server.MapQuery<ExportHistory, ExportView>(export.HandleAsync);
        server.MapQuery<ExportAudit, ExportView>(export.HandleAsync);
    }
}
