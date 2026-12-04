using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsIntegration;

internal sealed class CountingItemStateStore(IItemStateStore inner) : IItemStateStore
{
    public int CandidateReads { get; private set; }

    public HashSet<ItemId> ItemsRead { get; } = [];

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken) => CountAsync(inner.ListAsync(jobId, cancellationToken));

    public Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.ListIdsAsync(jobId, cancellationToken);

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken) => CountAsync(inner.ListAsync(jobId, itemIds, cancellationToken));

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken) => CountAsync(inner.ListAtPathsAsync(jobId, paths, cancellationToken));

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListRenameCandidatesAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        CandidateReads++;

        return CountAsync(inner.ListRenameCandidatesAsync(jobId, cancellationToken));
    }

    public Task<Result<bool, StoreError>> HasLocallyMissingAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.HasLocallyMissingAsync(jobId, cancellationToken);

    private async Task<Result<IReadOnlyList<StoredItem>, StoreError>> CountAsync(Task<Result<IReadOnlyList<StoredItem>, StoreError>> read)
    {
        var result = await read;
        if (result is Ok<IReadOnlyList<StoredItem>, StoreError> ok) ItemsRead.UnionWith(ok.Value.Select(item => item.ItemId));

        return result;
    }
}
