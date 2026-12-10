using AStarDev.CloudSync.Presentation.Platform;

namespace AStarDev.CloudSync.Web.Platform;

/// <summary>
/// Serves the shared view models' folder dialog with a folder browser the page draws from this state. The server runs on the user's machine, so its folders are the user's folders.
/// It lists only the folders of the folder shown: never files, hidden folders or links, which could lead outside what the user browses to. One per circuit.
/// </summary>
/// <param name="startFolder">The folder each dialog opens in, normally the user's home folder.</param>
internal sealed class ServerFolderPicker(string startFolder) : IFolderPicker
{
    private TaskCompletionSource<string?>? choosing;

    /// <summary>Raised when the dialog opens, moves to another folder or closes, so the page re-renders.</summary>
    public event EventHandler? Changed;

    /// <summary>True while a <see cref="PickFolderAsync"/> waits for the user.</summary>
    public bool IsOpen => choosing is not null;

    /// <summary>The full path of the folder shown. Empty until the first dialog opens.</summary>
    public string CurrentFolder { get; private set; } = string.Empty;

    /// <summary>The names of the folders inside <see cref="CurrentFolder"/>, in name order ignoring case.</summary>
    public IReadOnlyList<string> Folders { get; private set; } = [];

    /// <summary>True when <see cref="CurrentFolder"/> could not be listed, such as for lack of permission.</summary>
    public bool IsUnreadable { get; private set; }

    /// <inheritdoc/>
    /// <remarks>Opens the dialog in the start folder; a dialog still open is dismissed first. Completes when the user chooses or cancels.</remarks>
    public async Task<string?> PickFolderAsync(CancellationToken cancellationToken)
    {
        Close(choosing, null);
        var pick = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        choosing = pick;
        Show(startFolder);
        await using var registration = cancellationToken.Register(() =>
        {
            if (!pick.TrySetCanceled(cancellationToken)) return;

            Closed(pick);
        });

        return await pick.Task;
    }

    /// <summary>Shows the folder <paramref name="name"/> inside the folder shown. A name that is not in <see cref="Folders"/> is ignored, so no path can be typed in.</summary>
    /// <param name="name">One of <see cref="Folders"/>.</param>
    public void Open(string name)
    {
        if (Folders.Contains(name)) Show(Path.Combine(CurrentFolder, name));
    }

    /// <summary>Shows the folder that holds the folder shown. Does nothing at the root.</summary>
    public void Up()
    {
        if (Directory.GetParent(CurrentFolder) is { } parent) Show(parent.FullName);
    }

    /// <summary>Closes the dialog and returns <see cref="CurrentFolder"/>.</summary>
    public void Choose() => Close(choosing, CurrentFolder);

    /// <summary>Closes the dialog and returns no folder.</summary>
    public void Cancel() => Close(choosing, null);

    private void Close(TaskCompletionSource<string?>? pick, string? folder)
    {
        if (pick is null || !pick.TrySetResult(folder)) return;

        Closed(pick);
    }

    private void Closed(TaskCompletionSource<string?> pick)
    {
        if (choosing == pick) choosing = null;
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private void Show(string folder)
    {
        CurrentFolder = folder;
        try
        {
            Folders = [.. new DirectoryInfo(folder).EnumerateDirectories().Where(Listable).Select(found => found.Name).Order(StringComparer.OrdinalIgnoreCase)];
            IsUnreadable = false;
        }
        catch (Exception unreadable) when (unreadable is UnauthorizedAccessException or IOException)
        {
            Folders = [];
            IsUnreadable = true;
        }

        Changed?.Invoke(this, EventArgs.Empty);
    }

    private static bool Listable(DirectoryInfo folder) => folder.LinkTarget is null && !folder.Attributes.HasFlag(FileAttributes.Hidden) && !folder.Name.StartsWith('.');
}
