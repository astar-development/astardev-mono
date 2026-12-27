using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IKnownSnapshotStore"/>. A commit applies the staged change and deletes it in one save, so a crash leaves either both or neither.</summary>
internal sealed class KnownSnapshotStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IKnownSnapshotStore, IStagedKnownSnapshotStore
{
    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => OfJob(context, jobId), cancellationToken);

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<ItemId>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await OfJob(context, jobId).Select(row => row.ItemId).ToListAsync(token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => WithIds(context, itemIds), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => AtPaths(context, jobId, paths), cancellationToken);

    /// <summary>The baselines of a job, found through the <c>(SyncJobId, Path)</c> index.</summary>
    internal static IQueryable<KnownSnapshotEntity> OfJob(CloudSyncDbContext context, SyncJobId jobId)
        => context.KnownSnapshots.AsNoTracking().Where(row => row.SyncJobId == jobId);

    /// <summary>The baselines of any of the given items, of every job, filtered in SQL. It leaves the job out of the filter so SQLite looks each item up by primary key instead of reading every baseline of the job; the caller keeps only the baselines of its job.</summary>
    internal static IQueryable<KnownSnapshotEntity> WithIds(CloudSyncDbContext context, IReadOnlyCollection<ItemId> itemIds)
        => context.KnownSnapshots.AsNoTracking().Where(row => EF.Parameter(itemIds).Contains(row.ItemId));

    /// <summary>The baselines of a job at any of the given paths, filtered in SQL. The paths are one JSON parameter, so any number fits, and the <c>(SyncJobId, Path)</c> index serves each one.</summary>
    internal static IQueryable<KnownSnapshotEntity> AtPaths(CloudSyncDbContext context, SyncJobId jobId, IReadOnlyCollection<RelativePath> paths)
        => context.KnownSnapshots.AsNoTracking().Where(row => row.SyncJobId == jobId && EF.Parameter(paths).Contains(row.Path));

    private async Task<Result<IReadOnlyList<KnownEntry>, StoreError>> ListWhereAsync(SyncJobId jobId, Func<CloudSyncDbContext, IQueryable<KnownSnapshotEntity>> baselines, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<KnownEntry>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await baselines(context).AsNoTracking().ToListAsync(token).ConfigureAwait(false);

            return [.. rows.Where(row => row.SyncJobId == jobId).Select(row => new KnownEntry(row.ItemId, row.ToSnapshot()))];
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> StageAsync(SyncJobId jobId, OperationId operationId, ItemId itemId, KnownSnapshot? target, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await context.StagedKnownSnapshots.Where(row => row.OperationId == operationId).ExecuteDeleteAsync(token).ConfigureAwait(false);
            context.StagedKnownSnapshots.Add(ToStaged(jobId, operationId, itemId, target));
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> CommitAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var staged = await context.StagedKnownSnapshots.SingleOrDefaultAsync(row => row.OperationId == operationId, token).ConfigureAwait(false);
            if (staged is null) return Unit.Instance;

            if (staged.Remove) await RemoveBaselineAndRowsAsync(context, staged.SyncJobId, staged.ItemId, token).ConfigureAwait(false);
            else await ReplaceBaselineAsync(context, staged, token).ConfigureAwait(false);

            context.StagedKnownSnapshots.Remove(staged);
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> DiscardAsync(OperationId operationId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await context.StagedKnownSnapshots.Where(row => row.OperationId == operationId).ExecuteDeleteAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    private static async Task ReplaceBaselineAsync(CloudSyncDbContext context, StagedKnownEntity staged, CancellationToken cancellationToken)
    {
        var current = await context.KnownSnapshots.SingleOrDefaultAsync(row => row.ItemId == staged.ItemId, cancellationToken).ConfigureAwait(false);
        if (current is not null) context.KnownSnapshots.Remove(current);
        context.KnownSnapshots.Add(new KnownSnapshotEntity { ItemId = staged.ItemId, SyncJobId = staged.SyncJobId, Path = staged.Path, Size = staged.Size, ModifiedUtc = staged.ModifiedUtc, ETag = staged.ETag, Hash = staged.Hash });
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> RemoveAsync(SyncJobId jobId, ItemId itemId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await RemoveBaselineAndRowsAsync(context, jobId, itemId, token).ConfigureAwait(false);
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <summary>Marks the baseline of an item and the item rows its identity left behind, including a local-only row at the baseline path, for deletion on the next save of the context.</summary>
    internal static Task RemoveBaselineAndRowsAsync(CloudSyncDbContext context, SyncJobId jobId, ItemId itemId, CancellationToken cancellationToken)
        => RemoveBaselinesAndRowsAsync(context, jobId, [itemId], cancellationToken);

    /// <summary>Does what <see cref="RemoveBaselineAndRowsAsync"/> does for several items, with the same number of queries however many there are.</summary>
    internal static async Task RemoveBaselinesAndRowsAsync(CloudSyncDbContext context, SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
    {
        var baselines = await context.KnownSnapshots.Where(row => EF.Parameter(itemIds).Contains(row.ItemId)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var paths = baselines.Select(row => row.Path).ToList();
        var localOnly = new RemoteItemId(string.Empty);
        // Two queries, not one OR, so each keeps its own index.
        var named = await context.Items.Where(row => EF.Parameter(itemIds).Contains(row.Id)).ToListAsync(cancellationToken).ConfigureAwait(false);
        var left = await context.Items.Where(row => row.SyncJobId == jobId && row.RemoteItemId == localOnly && EF.Parameter(paths).Contains(row.LocalPath)).ToListAsync(cancellationToken).ConfigureAwait(false);

        context.KnownSnapshots.RemoveRange(baselines);
        context.Items.RemoveRange(named.Union(left));
    }

    /// <summary>The staged row for an operation; a <see langword="null"/> target becomes a row that removes the baseline.</summary>
    internal static StagedKnownEntity ToStaged(SyncJobId jobId, OperationId operationId, ItemId itemId, KnownSnapshot? target)
        => target is null
            ? new StagedKnownEntity { OperationId = operationId, SyncJobId = jobId, ItemId = itemId, Remove = true, Path = new RelativePath(string.Empty) }
            : new StagedKnownEntity { OperationId = operationId, SyncJobId = jobId, ItemId = itemId, Path = target.Path, Size = target.Size, ModifiedUtc = target.ModifiedUtc, ETag = target.ETag, Hash = target.Fingerprint?.Value };

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
