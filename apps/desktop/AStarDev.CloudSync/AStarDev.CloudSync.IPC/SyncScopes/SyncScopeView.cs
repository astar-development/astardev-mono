namespace AStarDev.CloudSync.IPC;

/// <summary>One remote folder or file included in or excluded from a job's synchronisation.</summary>
/// <param name="RemoteRootId">The <see cref="RemoteFolderView.Id"/> of the folder.</param>
public sealed record SyncScopeView(string RemoteRootId)
{
    /// <summary>The folder's path from the drive root.</summary>
    public string Path { get; init; } = string.Empty;

    /// <summary>True when the folder is excluded from a selected ancestor.</summary>
    public bool IsExcluded { get; init; }
}
