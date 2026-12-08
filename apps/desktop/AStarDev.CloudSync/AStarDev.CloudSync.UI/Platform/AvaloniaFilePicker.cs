using AStarDev.CloudSync.Presentation.Application;
using AStarDev.CloudSync.Presentation.Platform;
using AStarDev.CloudSync.UI.Tray;
using Avalonia.Platform.Storage;

namespace AStarDev.CloudSync.UI.Platform;

/// <summary>Shows the platform's save and open dialogs, owned by the main window.</summary>
/// <param name="shell">Supplies the main window the dialog opens over.</param>
internal sealed class AvaloniaFilePicker(AvaloniaShell shell) : IFilePicker
{
    /// <inheritdoc/>
    /// <remarks>Also returns <see langword="null"/> when the main window is not attached yet, or when the chosen file has no local path, which does not happen for local disks.</remarks>
    public async Task<string?> PickSaveFileAsync(string suggestedName, CancellationToken cancellationToken)
    {
        if (shell.Window is not { } owner) return null;

        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions { Title = PresentationConstants.SaveFileTitle, SuggestedFileName = suggestedName, DefaultExtension = Path.GetExtension(suggestedName).TrimStart('.') }).WaitAsync(cancellationToken);

        return file?.TryGetLocalPath();
    }

    /// <inheritdoc/>
    /// <remarks>Also returns <see langword="null"/> when the main window is not attached yet, or when the chosen file has no local path.</remarks>
    public async Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken)
    {
        if (shell.Window is not { } owner) return null;

        var files = await owner.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions { Title = title, AllowMultiple = false, FileTypeFilter = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }] }).WaitAsync(cancellationToken);

        return files.Count == 0 ? null : files[0].TryGetLocalPath();
    }
}
