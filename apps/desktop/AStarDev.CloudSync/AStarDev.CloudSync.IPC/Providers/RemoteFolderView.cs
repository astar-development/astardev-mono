namespace AStarDev.CloudSync.IPC;

/// <summary>One remote folder, or file when asked for, as the UI shows it in the tree.</summary>
/// <param name="Id">The provider's id for the folder. Pass it to <see cref="GetRemoteFolders"/> to list what is inside.</param>
/// <param name="Name">The folder's own name, without the path above it.</param>
public sealed record RemoteFolderView(string Id, string Name)
{
    /// <summary>True for a file, which holds nothing to list. Only listed when <see cref="GetRemoteFolders.IncludeFiles"/> is set.</summary>
    public bool IsFile { get; init; }
}
