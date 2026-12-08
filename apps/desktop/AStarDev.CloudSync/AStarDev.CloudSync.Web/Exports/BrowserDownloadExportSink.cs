using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Exports;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.FunctionalParadigm;
using Microsoft.JSInterop;

namespace AStarDev.CloudSync.Web.Exports;

/// <summary>Sends an export to the browser as a download. The browser decides where it is saved, so nothing is asked before the daemon is.</summary>
/// <param name="js">The circuit's script runtime.</param>
/// <param name="localisation">Words a download failure.</param>
internal sealed class BrowserDownloadExportSink(IJSRuntime js, ILocalisationService localisation) : IExportSink
{
    /// <inheritdoc />
    public async Task<Result<Unit, ConnectFailure>> DeliverAsync(string suggestedName, Func<CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken)
        => await fetch(cancellationToken).BindAsync(file => DownloadAsync(suggestedName, file, cancellationToken));

    private async Task<Result<Unit, ConnectFailure>> DownloadAsync(string name, byte[] file, CancellationToken cancellationToken)
    {
        try
        {
            using var content = new DotNetStreamReference(new MemoryStream(file));
            await js.InvokeVoidAsync("cloudSync.download", cancellationToken, name, content);

            return new Ok<Unit, ConnectFailure>(Unit.Instance);
        }
        catch (JSException exception)
        {
            return new Fail<Unit, ConnectFailure>(new ConnectFailure(localisation.Format(OperationsText.ExportFailed, ("path", name), ("reason", exception.Message))));
        }
    }
}
