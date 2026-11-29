namespace AStarDev.CloudSync.Persistence;

/// <summary>One stored item with its local and its remote snapshot, as one row of the item store's left join.</summary>
internal sealed class ItemWithSnapshots
{
    /// <summary>The item row.</summary>
    public required ItemEntity Item { get; init; }

    /// <summary>The item's local snapshot; <see langword="null"/> when the item was never seen on disk.</summary>
    public ItemSnapshotEntity? Local { get; init; }

    /// <summary>The item's remote snapshot; <see langword="null"/> when the provider never reported the item.</summary>
    public ItemSnapshotEntity? Remote { get; init; }
}
