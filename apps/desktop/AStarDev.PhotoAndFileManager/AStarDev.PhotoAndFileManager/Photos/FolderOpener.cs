using System.Diagnostics;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Photos;

/// <summary>Shows a folder in the desktop's file manager; tests stand in for it, so they never launch a process.</summary>
internal interface IFolderOpener
{
    /// <summary>Opens <paramref name="folder"/> in the file manager.</summary>
    /// <returns><see cref="Unit"/>; or why the file manager could not be started.</returns>
    Result<Unit, string> Open(string folder);
}

/// <summary>Opens a folder with <c>xdg-open</c>, the freedesktop way to open anything in the user's chosen application.</summary>
internal sealed class XdgFolderOpener : IFolderOpener
{
    /// <inheritdoc/>
    public Result<Unit, string> Open(string folder)
        => Try.Run(() =>
        {
            using var process = Process.Start(new ProcessStartInfo("xdg-open") { ArgumentList = { folder }, UseShellExecute = false });

            return Unit.Instance;
        }).ToResult(exception => exception.Message);
}
