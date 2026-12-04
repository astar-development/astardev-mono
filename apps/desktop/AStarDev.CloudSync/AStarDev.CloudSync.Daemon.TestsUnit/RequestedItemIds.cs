using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.TestsUnit;

internal sealed class RequestedItemIds : IItemStateStore
{
    private IItemStateStore inner = null!;

    public List<ItemId> Requested { get; } = [];

    public IItemStateStore Wrap(IServiceProvider provider)
    {
        inner = ActivatorUtilities.CreateInstance<ItemStateStore>(provider);

        return this;
    }

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.ListAsync(jobId, cancellationToken);

    public Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.ListIdsAsync(jobId, cancellationToken);

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
    {
        Requested.AddRange(itemIds);

        return inner.ListAsync(jobId, itemIds, cancellationToken);
    }

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken) => inner.ListAtPathsAsync(jobId, paths, cancellationToken);

    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListRenameCandidatesAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.ListRenameCandidatesAsync(jobId, cancellationToken);

    public Task<Result<bool, StoreError>> HasLocallyMissingAsync(SyncJobId jobId, CancellationToken cancellationToken) => inner.HasLocallyMissingAsync(jobId, cancellationToken);
}
