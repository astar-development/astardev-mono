using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Where the last reconciled state of each item is kept. Only the sync engine writes it, and only after an operation succeeded: a change is staged for an operation
/// and applied by <see cref="CommitAsync"/>. Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IKnownSnapshotStore
{
    /// <summary>Lists the baselines of a job.</summary>
    /// <param name="jobId">The job whose baselines to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>One entry per item that was ever reconciled; empty when none; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken);

    /// <summary>Lists the ids of the items of a job that have a baseline, without the baselines, so a whole job can be walked a few items at a time.</summary>
    /// <param name="jobId">The job whose baselines to list.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>One id per item that was ever reconciled; empty when none; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken);

    /// <summary>Lists the baselines of only the given items of a job, so describing a few items does not read the whole job.</summary>
    /// <param name="jobId">The job whose baselines to read.</param>
    /// <param name="itemIds">The items to read. An item that was never reconciled is skipped.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>One entry per requested item that has a baseline; empty when none or when <paramref name="itemIds"/> is empty; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken);

    /// <summary>Lists the baselines of a job whose path is any of the given paths, so the items that once lived at a path can be found without reading the whole job.</summary>
    /// <param name="jobId">The job whose baselines to read.</param>
    /// <param name="paths">The baseline paths to read. A path no baseline has is skipped.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>Every baseline at the paths; empty when none or when <paramref name="paths"/> is empty; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken);

    /// <summary>Records what the baseline of an item becomes once an operation succeeds. The baseline itself does not change yet.</summary>
    /// <param name="jobId">The job the operation belongs to.</param>
    /// <param name="operationId">The operation whose success applies the change. Staging again for the same operation replaces the earlier change.</param>
    /// <param name="itemId">The item whose baseline changes.</param>
    /// <param name="target">The new baseline; null removes the baseline, as after a delete.</param>
    /// <param name="cancellationToken">Cancelling before the write completes stages nothing.</param>
    /// <returns>Success, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> StageAsync(SyncJobId jobId, OperationId operationId, ItemId itemId, KnownSnapshot? target, CancellationToken cancellationToken);

    /// <summary>Applies the change staged for a succeeded operation and forgets it.</summary>
    /// <param name="operationId">The operation that succeeded.</param>
    /// <param name="cancellationToken">Cancelling before the write completes applies nothing.</param>
    /// <returns>Success, also when nothing was staged for the operation or it was already applied, so calling twice is safe; or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> CommitAsync(OperationId operationId, CancellationToken cancellationToken);

    /// <summary>Removes the baseline of an item that is gone from both sides, together with the item rows that identity left behind, so the item is treated as new if it ever reappears.</summary>
    /// <param name="jobId">The job the item belongs to.</param>
    /// <param name="itemId">The item whose baseline and rows to remove.</param>
    /// <param name="cancellationToken">Cancelling before the write completes removes nothing.</param>
    /// <returns>Success, also when the item has no baseline or rows left, so calling twice is safe; or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> RemoveAsync(SyncJobId jobId, ItemId itemId, CancellationToken cancellationToken);
}
