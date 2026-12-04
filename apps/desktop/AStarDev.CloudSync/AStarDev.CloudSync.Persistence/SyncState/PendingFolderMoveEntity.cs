using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>A remote folder rename whose local folder is still to be moved.</summary>
internal sealed class PendingFolderMoveEntity
{
    /// <summary>Primary key, assigned in the order the renames were applied.</summary>
    public long Id { get; set; }

    /// <summary>The job the folder belongs to; the record goes when the job goes.</summary>
    public SyncJobId SyncJobId { get; set; }

    /// <summary>Where the local folder still is.</summary>
    public RelativePath FromPath { get; set; }

    /// <summary>Where the provider now reports it.</summary>
    public RelativePath ToPath { get; set; }
}
