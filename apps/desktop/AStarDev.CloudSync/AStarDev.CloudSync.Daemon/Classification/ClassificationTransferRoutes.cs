using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for exporting and importing the classification file.</summary>
internal sealed class ClassificationTransferRoutes(ClassificationTransferHandler transfer) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapQuery<ExportClassification, ClassificationExportPartView>(transfer.ExportAsync);
        server.MapCommand<ImportClassification>(transfer.ImportAsync);
        server.MapQuery<GetClassificationImportSummary, ClassificationImportSummaryView>((query, _) => Task.FromResult(transfer.Summary(query)));
    }
}
