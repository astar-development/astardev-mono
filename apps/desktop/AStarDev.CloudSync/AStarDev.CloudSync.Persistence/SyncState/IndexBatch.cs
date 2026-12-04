using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>One write of observed items: the context it goes into, the rows and newest snapshots already loaded for it, and when the items were seen.</summary>
/// <typeparam name="TKey">What an observation is matched to a row by: the remote id or the local path.</typeparam>
/// <param name="Context">The context the write goes into.</param>
/// <param name="JobId">The job the items belong to.</param>
/// <param name="Known">The rows loaded for the batch; new rows are added to it.</param>
/// <param name="Snapshots">The loaded snapshot of each row from the side being observed.</param>
/// <param name="ObservedUtc">When the items were seen.</param>
internal sealed record IndexBatch<TKey>(CloudSyncDbContext Context, SyncJobId JobId, Dictionary<TKey, ItemEntity> Known, Dictionary<ItemId, ItemSnapshotEntity> Snapshots, DateTimeOffset ObservedUtc)
    where TKey : notnull;
