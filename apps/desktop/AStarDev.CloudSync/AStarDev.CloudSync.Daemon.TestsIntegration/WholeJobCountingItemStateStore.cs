using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsIntegration;

internal sealed class WholeJobCountingItemStateStore(IItemStateStore inner) : IItemStateStore
{
    public int WholeJobReads { get; private set; }

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        WholeJobReads++;

        return inner.ListAsync(jobId, cancellationToken);
    }

    public Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.ListIdsAsync(jobId, cancellationToken);

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken) => inner.ListAsync(jobId, itemIds, cancellationToken);

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken) => inner.ListAtPathsAsync(jobId, paths, cancellationToken);

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListRenameCandidatesAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.ListRenameCandidatesAsync(jobId, cancellationToken);

    public Task<Result<bool, StoreError>> HasLocallyMissingAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.HasLocallyMissingAsync(jobId, cancellationToken);
}
