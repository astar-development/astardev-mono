using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The stored identity bridge between the database, the filesystem and the provider for one file or folder.</summary>
internal sealed class ItemEntity
{
    /// <summary>Primary key; stays the same when the item is renamed or moved.</summary>
    public ItemId Id { get; set; }

    /// <summary>The job the item belongs to; deleting the job deletes its items.</summary>
    public SyncJobId SyncJobId { get; set; }

    /// <summary>Whether the item is a file or a folder.</summary>
    public ItemType ItemType { get; set; }

    /// <summary>The row of the folder the provider last reported the item in; <see langword="null"/> when that folder is not stored for the job, as for a top-level item. Deleting a folder through delta also deletes every row linked below it.</summary>
    public ItemId? ParentItemId { get; set; }

    /// <summary>The provider's stable id for the item.</summary>
    public RemoteItemId RemoteItemId { get; set; }

    /// <summary>The item's current location under the job's local root.</summary>
    public RelativePath LocalPath { get; set; }

    /// <summary>When the item was first seen.</summary>
    public DateTimeOffset CreatedUtc { get; set; }

    /// <summary>When the item was last changed.</summary>
    public DateTimeOffset UpdatedUtc { get; set; }
}
