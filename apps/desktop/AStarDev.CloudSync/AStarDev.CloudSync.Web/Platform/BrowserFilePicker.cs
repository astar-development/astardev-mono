using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Platform;
using Microsoft.AspNetCore.Components.Forms;

namespace AStarDev.CloudSync.Web.Platform;

/// <summary>
/// Serves the shared view models' open dialog from a file the user already chose in the page's <see cref="InputFile"/>.
/// The browser cannot be asked for a file from the server, so the page offers the chosen file through <see cref="OfferAsync"/>, and the next <see cref="PickOpenFileAsync"/> in it uploads that file to a temporary copy and returns its path.
/// The copy is deleted when <see cref="OfferAsync"/> ends.
/// </summary>
internal sealed class BrowserFilePicker : IFilePicker
{
    private IBrowserFile? offered;
    private string? uploaded;

    /// <summary>Offers <paramref name="file"/> to every <see cref="PickOpenFileAsync"/> while <paramref name="run"/> runs, then deletes the temporary copy.</summary>
    /// <param name="file">The file the user chose in the page.</param>
    /// <param name="run">The work that asks for the file, such as an import command.</param>
    /// <returns>A task that completes when <paramref name="run"/> has finished and the copy is gone.</returns>
    public async Task OfferAsync(IBrowserFile file, Func<Task> run)
    {
        offered = file;
        try
        {
            await run();
        }
        finally
        {
            offered = null;
            if (uploaded is { } path) File.Delete(path);

            uploaded = null;
        }
    }

    /// <summary>The browser decides where a download is saved, so the web UI delivers exports through its export sink and never asks for a save path.</summary>
    /// <param name="suggestedName">Unused.</param>
    /// <param name="cancellationToken">Unused.</param>
    /// <returns>Never returns.</returns>
    /// <exception cref="NotSupportedException">Always.</exception>
    public Task<string?> PickSaveFileAsync(string suggestedName, CancellationToken cancellationToken)
        => throw new NotSupportedException("The web UI saves files as browser downloads through IExportSink.");

    /// <summary>Uploads the offered file to a temporary copy readable only by this user.</summary>
    /// <param name="title">Unused: the browser showed its own dialog.</param>
    /// <param name="cancellationToken">Cancelling abandons the upload.</param>
    /// <returns>The path of the copy, or <see langword="null"/> when no file is offered.</returns>
    public async Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken)
    {
        if (offered is not { } file) return null;

        var path = Path.Combine(Path.GetTempPath(), $"cloudsync-import-{Guid.NewGuid():N}.json");
        uploaded = path;
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows()) options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;

        await using var copy = new FileStream(path, options);
        if (file.Size > ClassificationTransferLimits.MaxImportSize)
        {
            // An empty copy of the same length lets the import refuse it as too large without uploading it.
            copy.SetLength(file.Size);

            return path;
        }

        await using var upload = file.OpenReadStream(file.Size, cancellationToken);
        await upload.CopyToAsync(copy, cancellationToken);

        return path;
    }
}
