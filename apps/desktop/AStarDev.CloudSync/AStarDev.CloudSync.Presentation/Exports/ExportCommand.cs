using System.Text;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Exports;

/// <summary>Fetches an export from the daemon and hands it to the user interface's <see cref="IExportSink"/>. Shared by the History, Audit and Classifications screens.</summary>
/// <param name="createClient">Creates a fresh client per export; one client is one connection.</param>
/// <param name="sink">Delivers the file to the user.</param>
internal sealed class ExportCommand(Func<IIpcClient> createClient, IExportSink sink)
{
    /// <summary>Asks the daemon for <paramref name="query"/> and delivers its CSV, encoded as UTF-8.</summary>
    /// <param name="query">The export to ask for.</param>
    /// <param name="suggestedName">The file name offered to the user.</param>
    /// <param name="cancellationToken">Cancelling abandons the dialog, the wait or the delivery and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when the file was delivered or the user dismissed the dialog; otherwise the daemon failure, or a delivery failure worded for the user.</returns>
    public Task<Result<Unit, ConnectFailure>> RunAsync(IQuery<ExportView> query, string suggestedName, CancellationToken cancellationToken)
        => RunAsync(async (client, token) => (await client.QueryAsync(query, token).MapErrorAsync(ConnectFailure.From)).Map(export => Encoding.UTF8.GetBytes(export.Csv)), suggestedName, cancellationToken);

    /// <summary>As the query overload, for a file the caller reads from the daemon itself, such as one that takes several queries. Nothing is delivered unless <paramref name="fetch"/> succeeds.</summary>
    /// <param name="fetch">Reads the whole file over a connected client.</param>
    /// <param name="suggestedName">The file name offered to the user.</param>
    /// <param name="cancellationToken">Cancelling abandons the dialog, the wait or the delivery and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when the file was delivered or the user dismissed the dialog; otherwise the daemon failure, or a delivery failure worded for the user.</returns>
    public Task<Result<Unit, ConnectFailure>> RunAsync(Func<IIpcClient, CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, string suggestedName, CancellationToken cancellationToken)
        => sink.DeliverAsync(suggestedName, token => FetchAsync(fetch, token), cancellationToken);

    private async Task<Result<byte[], ConnectFailure>> FetchAsync(Func<IIpcClient, CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken)
    {
        await using var client = createClient();

        return await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From)
            .BindAsync(_ => fetch(client, cancellationToken));
    }
}
