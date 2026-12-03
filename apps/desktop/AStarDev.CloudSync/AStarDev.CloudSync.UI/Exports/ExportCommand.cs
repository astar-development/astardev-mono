using System.Text;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.FunctionalParadigm;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Platform;

namespace AStarDev.CloudSync.UI.Exports;

/// <summary>Asks the user where to save, fetches an export from the daemon and writes it there. Shared by the History, Audit and Classifications screens.</summary>
/// <param name="createClient">Creates a fresh client per export; one client is one connection.</param>
/// <param name="picker">Asks the user for the file.</param>
/// <param name="localisation">Words a save failure.</param>
internal sealed class ExportCommand(Func<IIpcClient> createClient, IFilePicker picker, ILocalisationService localisation)
{
    /// <summary>Asks for a file first, so a dismissed dialog costs the daemon nothing, then writes the daemon's answer to it, replacing the file when it exists.</summary>
    /// <param name="query">The export to ask for.</param>
    /// <param name="suggestedName">The file name the dialog offers.</param>
    /// <param name="cancellationToken">Cancelling abandons the dialog, the wait or the write and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when the file was written or the user dismissed the dialog; otherwise the daemon failure, or a save failure worded for the user.</returns>
    public Task<Result<Unit, ConnectFailure>> RunAsync(IQuery<ExportView> query, string suggestedName, CancellationToken cancellationToken)
        => RunAsync(async (client, token) => (await client.QueryAsync(query, token).MapErrorAsync(ConnectFailure.From)).Map(export => Encoding.UTF8.GetBytes(export.Csv)), suggestedName, cancellationToken);

    /// <summary>As the query overload, for a file the caller reads from the daemon itself, such as one that takes several queries. Nothing is written unless <paramref name="fetch"/> succeeds.</summary>
    /// <param name="fetch">Reads the whole file over a connected client.</param>
    /// <param name="suggestedName">The file name the dialog offers.</param>
    /// <param name="cancellationToken">Cancelling abandons the dialog, the wait or the write and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when the file was written or the user dismissed the dialog; otherwise the daemon failure, or a save failure worded for the user.</returns>
    public async Task<Result<Unit, ConnectFailure>> RunAsync(Func<IIpcClient, CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, string suggestedName, CancellationToken cancellationToken)
        => await Option.FromNullable(await picker.PickSaveFileAsync(suggestedName, cancellationToken)).Match(
            path => ExportAsync(fetch, path, cancellationToken),
            () => Task.FromResult<Result<Unit, ConnectFailure>>(new Ok<Unit, ConnectFailure>(Unit.Instance)));

    private async Task<Result<Unit, ConnectFailure>> ExportAsync(Func<IIpcClient, CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, string path, CancellationToken cancellationToken)
    {
        await using var client = createClient();

        return await ConnectAsync(client, cancellationToken)
            .BindAsync(_ => fetch(client, cancellationToken))
            .BindAsync(file => SaveAsync(path, file, cancellationToken));
    }

    private static async Task<Result<Unit, ConnectFailure>> ConnectAsync(IIpcClient client, CancellationToken cancellationToken)
        => await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From);

    private async Task<Result<Unit, ConnectFailure>> SaveAsync(string path, byte[] file, CancellationToken cancellationToken)
        => (await Try.RunAsync(async token =>
        {
            await File.WriteAllBytesAsync(path, file, token);

            return Unit.Instance;
        }, cancellationToken))
        .ToResult(exception => new ConnectFailure(localisation.Format(OperationsText.ExportFailed, ("path", path), ("reason", exception.Message))));
}
