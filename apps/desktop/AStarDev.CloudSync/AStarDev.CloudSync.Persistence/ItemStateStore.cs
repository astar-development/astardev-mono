using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IItemStateStore"/>. It reads each file with its one snapshot per side in a single query: the item left-joined to its <c>Local</c> and its <c>Remote</c> snapshot.</summary>
internal sealed class ItemStateStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IItemStateStore
{
    private static readonly RemoteItemId Unlinked = new(string.Empty);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => context.Items.Where(row => row.SyncJobId == jobId && row.ItemType == ItemType.File), cancellationToken);

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<ItemId>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await context.Items.AsNoTracking().Where(row => row.SyncJobId == jobId && row.ItemType == ItemType.File).Select(row => row.Id).ToListAsync(token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(exception => (StoreError)new StorageFailed(exception.Message));
    }

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => WithIds(context, itemIds), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => context.Items.Where(row => row.SyncJobId == jobId && row.ItemType == ItemType.File && EF.Parameter(paths).Contains(row.LocalPath)), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListRenameCandidatesAsync(SyncJobId jobId, CancellationToken cancellationToken)
        => ListWhereAsync(jobId, context => RenameCandidates(context, jobId), cancellationToken);

    /// <summary>The files with any of the given ids, of every job, filtered in SQL. It leaves the job out of the filter so SQLite looks each id up by primary key instead of reading every row of the job; the caller keeps only the rows of its job.</summary>
    internal static IQueryable<ItemEntity> WithIds(CloudSyncDbContext context, IReadOnlyCollection<ItemId> itemIds)
        => context.Items.Where(row => row.ItemType == ItemType.File && EF.Parameter(itemIds).Contains(row.Id));

    /// <summary>Left-joins each of the files to its local and its remote snapshot, one row per file since each item has at most one snapshot per side.</summary>
    internal static IQueryable<ItemWithSnapshots> WithSnapshots(CloudSyncDbContext context, IQueryable<ItemEntity> files)
        => from item in files.AsNoTracking()
           join localRow in Side(context, SnapshotSource.Local) on item.Id equals localRow.ItemId into locals
           from local in locals.DefaultIfEmpty()
           join remoteRow in Side(context, SnapshotSource.Remote) on item.Id equals remoteRow.ItemId into remotes
           from remote in remotes.DefaultIfEmpty()
           select new ItemWithSnapshots { Item = item, Local = local, Remote = remote };

    private static IQueryable<ItemEntity> RenameCandidates(CloudSyncDbContext context, SyncJobId jobId)
    {
        var known = context.KnownSnapshots;
        var onDisk = Side(context, SnapshotSource.Local).Where(snapshot => snapshot.Size != ILocalObservationStore.DeletedSize);

        return context.Items
            .Where(row => row.SyncJobId == jobId && row.ItemType == ItemType.File)
            .Where(row => known.Any(baseline => baseline.ItemId == row.Id) ? !onDisk.Any(snapshot => snapshot.ItemId == row.Id) : row.RemoteItemId == Unlinked && onDisk.Any(snapshot => snapshot.ItemId == row.Id));
    }

    private async Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListWhereAsync(SyncJobId jobId, Func<CloudSyncDbContext, IQueryable<ItemEntity>> files, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<StoredItem>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await WithSnapshots(context, files(context)).ToListAsync(token).ConfigureAwait(false);

            return rows.Where(row => row.Item.SyncJobId == jobId).Select(row => ToStoredItem(row.Item, row.Local, row.Remote)).ToList();
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(exception => (StoreError)new StorageFailed(exception.Message));
    }

    private static IQueryable<ItemSnapshotEntity> Side(CloudSyncDbContext context, SnapshotSource source) => context.ItemSnapshots.AsNoTracking().Where(snapshot => snapshot.SnapshotSource == source);

    private static StoredItem ToStoredItem(ItemEntity item, ItemSnapshotEntity? seen, ItemSnapshotEntity? reported)
    {
        var local = seen is not null && seen.Size != ILocalObservationStore.DeletedSize
            ? new LocalSnapshot(item.LocalPath, seen.Size, seen.ModifiedUtc, ToIdentity(seen), seen.Hash is { } hash ? new ContentFingerprint(hash) : null)
            : null;
        var remote = reported is not null
            ? new RemoteSnapshot(item.RemoteItemId, item.LocalPath, reported.Size, reported.ModifiedUtc, reported.ETag ?? new ETag(string.Empty), reported.CTag is { } tag ? new CTag(tag) : null, reported.Hash is { } digest ? new ContentFingerprint(digest) : null)
            : null;

        return new StoredItem(item.Id, item.RemoteItemId, item.LocalPath, local, remote, seen is null ? null : ToIdentity(seen), seen is not null);
    }

    private static LocalIdentity? ToIdentity(ItemSnapshotEntity snapshot) => snapshot.LocalIdentity is { } text ? new LocalIdentity(text) : null;
}
