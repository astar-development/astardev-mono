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

    /// <summary>The row of the folder the provider last reported the item in; <see langword="null"/> when that folder is not stored for the job, as for a top-level item. Deleting a folder through delta also forgets the remote side of every row linked below it; a file still on disk stays as a
    /// local-only row.</summary>
    public ItemId? ParentItemId { get; set; }

    /// <summary>The parent folder's provider id while no row for it is stored, so <see cref="ParentItemId"/> can be set once it is listed; <see langword="null"/> when the item is linked or no parent was reported.</summary>
    public RemoteItemId? UnlinkedParentRemoteItemId { get; set; }

    /// <summary>The provider's stable id for the item.</summary>
    public RemoteItemId RemoteItemId { get; set; }

    /// <summary>The item's current location under the job's local root.</summary>
    public RelativePath LocalPath { get; set; }

    /// <summary>Whether the item's <c>Local</c> snapshot records it on disk: <see langword="false"/> until the local observer first sees it and again once it records the deletion. It copies what the snapshot says so rename candidates can be found through an index instead of reading every file of
    /// the job.</summary>
    public bool IsOnDisk { get; set; }

    /// <summary>When the item was first seen.</summary>
    public DateTimeOffset CreatedUtc { get; set; }

    /// <summary>When the item was last changed.</summary>
    public DateTimeOffset UpdatedUtc { get; set; }

    /// <summary>The change number of the item's latest change to its path, presence on disk, snapshots or term links, from the <c>ChangeCounter</c> table. Database triggers write it, so the application only reads it.</summary>
    public long ChangeNumber { get; set; }
}
