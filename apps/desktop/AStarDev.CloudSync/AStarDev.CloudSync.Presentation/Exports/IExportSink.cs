using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Exports;

/// <summary>Hands a finished export to the user. The Avalonia UI saves it to a file the user picks; the web UI sends it to the browser as a download.</summary>
internal interface IExportSink
{
    /// <summary>
    /// Delivers the bytes <paramref name="fetch"/> returns under <paramref name="suggestedName"/>.
    /// A sink that asks the user something first, such as where to save, asks before it calls <paramref name="fetch"/>, so a dismissed dialog costs the daemon nothing.
    /// </summary>
    /// <param name="suggestedName">The file name offered to the user, including its extension.</param>
    /// <param name="fetch">Reads the whole file from the daemon. Nothing is delivered unless it succeeds.</param>
    /// <param name="cancellationToken">Cancelling abandons the delivery and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when the file was delivered or the user dismissed the dialog; otherwise the fetch failure, or a delivery failure worded for the user.</returns>
    Task<Result<Unit, ConnectFailure>> DeliverAsync(string suggestedName, Func<CancellationToken, Task<Result<byte[], ConnectFailure>>> fetch, CancellationToken cancellationToken);
}
