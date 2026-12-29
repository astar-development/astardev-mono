namespace AStarDev.CloudSync.Domain;

/// <summary>A remote folder, or a single file, included in or excluded from synchronisation as part of one sync job.</summary>
/// <param name="SyncJobId">The job the folder or file belongs to.</param>
/// <param name="RemoteRootId">The provider's id for the selected folder or file. A job holds each at most once.</param>
/// <param name="Path">Where the folder or file sits from the drive root, which is also where it sits below the job's local root. A <see cref="RemoteRootId"/> of <c>root</c> covers the whole drive whatever the path; any other scope with a default or empty path covers nothing.</param>
public sealed record SyncScope(SyncJobId SyncJobId, RemoteItemId RemoteRootId, RelativePath Path = default)
{
    /// <summary>True when this folder excludes its subtree from any included ancestor.</summary>
    public bool IsExcluded { get; init; }

    /// <summary>True when the scope names one file, which is followed on its own and covers nothing else.</summary>
    public bool IsFile { get; init; }
}
