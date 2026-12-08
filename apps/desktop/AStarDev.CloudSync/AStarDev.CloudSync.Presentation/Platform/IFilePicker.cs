namespace AStarDev.CloudSync.Presentation.Platform;

/// <summary>Lets the user choose a file to save to or open.</summary>
public interface IFilePicker
{
    /// <summary>Asks the user for a file to save to.</summary>
    /// <param name="suggestedName">The file name the dialog offers, including its extension.</param>
    /// <param name="cancellationToken">Cancelling abandons the dialog.</param>
    /// <returns>The chosen path, or <see langword="null"/> when the user dismissed the dialog.</returns>
    Task<string?> PickSaveFileAsync(string suggestedName, CancellationToken cancellationToken);

    /// <summary>Asks the user for a JSON file to open.</summary>
    /// <param name="title">The title of the dialog.</param>
    /// <param name="cancellationToken">Cancelling abandons the dialog.</param>
    /// <returns>The chosen path, or <see langword="null"/> when the user dismissed the dialog.</returns>
    Task<string?> PickOpenFileAsync(string title, CancellationToken cancellationToken);
}
