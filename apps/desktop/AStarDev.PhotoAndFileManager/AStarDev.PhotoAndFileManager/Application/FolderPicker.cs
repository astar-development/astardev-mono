using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>Asks the user for a folder.</summary>
internal interface IFolderPicker
{
    /// <summary>Shows the folder picker.</summary>
    /// <param name="title">The picker's title.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The folder's local path; none when the user cancels.</returns>
    Task<string?> PickFolderAsync(string title, CancellationToken cancellationToken);
}

/// <summary>Asks with the main window's storage provider.</summary>
internal sealed class AvaloniaFolderPicker : IFolderPicker
{
    /// <inheritdoc/>
    public async Task<string?> PickFolderAsync(string title, CancellationToken cancellationToken)
    {
        if (global::Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;

        var folders = await owner.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title }).WaitAsync(cancellationToken);

        return folders is [var folder, ..] ? folder.TryGetLocalPath() : null;
    }
}
