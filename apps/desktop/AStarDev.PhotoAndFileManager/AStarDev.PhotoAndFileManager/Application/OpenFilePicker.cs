using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>Asks the user which file to open; tests stand in for it, so they never open a dialog.</summary>
internal interface IOpenFilePicker
{
    /// <summary>Shows an open dialog for one JSON file.</summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="cancellationToken">Stops waiting.</param>
    /// <returns>The chosen file's absolute path; <see langword="null"/> when the user closes the dialog.</returns>
    Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken);
}

/// <summary>Shows the platform's open dialog over the main window.</summary>
internal sealed class AvaloniaOpenFilePicker : IOpenFilePicker
{
    /// <inheritdoc/>
    public async Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken)
    {
        if (global::Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = title,
            FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
        }).WaitAsync(cancellationToken);

        return files is [var file, ..] ? file.TryGetLocalPath() : null;
    }
}
