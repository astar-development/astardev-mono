using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Platform.Storage;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>Asks the user where to save a file; tests stand in for it, so they never open a dialog.</summary>
internal interface ISaveFilePicker
{
    /// <summary>Shows a save dialog offering CSV and JSON, starting with the type of <paramref name="suggestedName"/>.</summary>
    /// <param name="title">The dialog's title.</param>
    /// <param name="suggestedName">The file name to start with.</param>
    /// <returns>The chosen file's absolute path; <see langword="null"/> when the user closes the dialog.</returns>
    Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken);
}

/// <summary>Shows the platform's save dialog over the main window.</summary>
internal sealed class AvaloniaSaveFilePicker : ISaveFilePicker
{
    private static readonly FilePickerFileType Csv = new("CSV") { Patterns = ["*.csv"] };

    private static readonly FilePickerFileType Json = new("JSON") { Patterns = ["*.json"] };

    /// <inheritdoc/>
    /// <remarks>Also returns <see langword="null"/> when the main window is not open yet, or when the chosen file has no local path, which does not happen for local disks.</remarks>
    public async Task<string?> PickSaveFileAsync(string title, string suggestedName, CancellationToken cancellationToken)
    {
        if (global::Avalonia.Application.Current?.ApplicationLifetime is not IClassicDesktopStyleApplicationLifetime { MainWindow: { } owner }) return null;

        var file = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = suggestedName,
            DefaultExtension = Path.GetExtension(suggestedName).TrimStart('.'),
            FileTypeChoices = suggestedName.EndsWith(".json", StringComparison.OrdinalIgnoreCase) ? [Json, Csv] : [Csv, Json]
        }).WaitAsync(cancellationToken);

        return file?.TryGetLocalPath();
    }
}
