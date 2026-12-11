using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Remembers that an item row was deleted, so a client listing what changed since an instant learns it is gone. A database trigger writes every row; <see cref="RemovedItemPruningService"/> forgets old ones.</summary>
internal sealed class RemovedItemEntity
{
    /// <summary>The deleted item. Item ids are never reused.</summary>
    public ItemId ItemId { get; set; }

    /// <summary>When the item was deleted, by the database's clock; used only to prune after 30 days.</summary>
    public DateTimeOffset RemovedUtc { get; set; }

    /// <summary>The change number the deletion took, so a client following changes after a cursor learns of it.</summary>
    public long ChangeNumber { get; set; }
}
