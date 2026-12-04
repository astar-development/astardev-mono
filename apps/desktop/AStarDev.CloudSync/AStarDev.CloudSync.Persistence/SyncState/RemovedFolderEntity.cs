using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>A folder a remote delete removed from the index whose local folder is still to be dealt with. Keyed by job and path.</summary>
internal sealed class RemovedFolderEntity
{
    /// <summary>The job the folder belonged to; the record goes when the job goes.</summary>
    public SyncJobId SyncJobId { get; set; }

    /// <summary>The folder's path when it was deleted.</summary>
    public RelativePath Path { get; set; }
}
