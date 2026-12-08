using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.Exports;

/// <summary>Saves an export to a file the user picks, replacing the file when it exists.</summary>
/// <param name="picker">Asks the user for the file.</param>
/// <param name="localisation">Words a save failure.</param>
internal sealed class FileExportSink(IFilePicker picker, ILocalisationService localisation) : IExportSink
{
    /// <inheritdoc />
    public async Task<Result<Unit, ConnectFailure>> DeliverAsync(string suggestedName, Func<CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken)
        => await Option.FromNullable(await picker.PickSaveFileAsync(suggestedName, cancellationToken)).Match(
            path => fetch(cancellationToken).BindAsync(file => SaveAsync(path, file, cancellationToken)),
            () => Task.FromResult<Result<Unit, ConnectFailure>>(new Ok<Unit, ConnectFailure>(Unit.Instance)));

    private async Task<Result<Unit, ConnectFailure>> SaveAsync(string path, byte[] file, CancellationToken cancellationToken)
        => (await Try.RunAsync(async token =>
        {
            await File.WriteAllBytesAsync(path, file, token);

            return Unit.Instance;
        }, cancellationToken))
        .ToResult(exception => new ConnectFailure(localisation.Format(OperationsText.ExportFailed, ("path", path), ("reason", exception.Message))));
}
