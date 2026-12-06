using System.Runtime.CompilerServices;
using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="ILocalObservationStore"/>. A local-only item gets an empty remote id, so a later remote crawl never matches it by id.</summary>
internal sealed class LocalObservationStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : ILocalObservationStore
{
    // Recording reads before it writes, so a watcher and a download recording one new file together would both insert it.
    private readonly SemaphoreSlim recordGate = new(1, 1);

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<LocalSnapshot>, StoreError>> ListPresentAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> subtrees, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<LocalSnapshot>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var items = ItemsUnder(context, jobId, subtrees);
            var rows = await (from snapshot in context.ItemSnapshots.AsNoTracking()
                              join item in items.AsNoTracking() on snapshot.ItemId equals item.Id
                              where snapshot.SnapshotSource == SnapshotSource.Local
                              select new { item.LocalPath, Snapshot = snapshot }).ToListAsync(token).ConfigureAwait(false);

            return [.. rows.GroupBy(row => row.LocalPath)
                .Select(group => group.MaxBy(row => row.Snapshot.ObservedUtc)!)
                .Where(row => row.Snapshot.Size != ILocalObservationStore.DeletedSize)
                .Select(row => new LocalSnapshot(row.LocalPath, row.Snapshot.Size, row.Snapshot.ModifiedUtc, row.Snapshot.LocalIdentity is { } identity ? new LocalIdentity(identity) : null, row.Snapshot.Hash is { } hash ? new ContentFingerprint(hash) : null))];
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> RecordAsync(SyncJobId jobId, IReadOnlyList<LocalSnapshot> present, IReadOnlyList<RelativePath> deleted, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        await recordGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await RecordInTurnAsync(jobId, present, deleted, observedUtc, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            recordGate.Release();
        }
    }

    private async Task<Result<Unit, StoreError>> RecordInTurnAsync(SyncJobId jobId, IReadOnlyList<LocalSnapshot> present, IReadOnlyList<RelativePath> deleted, DateTimeOffset observedUtc, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<Unit, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            if (!await context.SyncJobs.AnyAsync(row => row.Id == jobId, token).ConfigureAwait(false)) return new Fail<Unit, StoreError>(new SyncJobNotFound(jobId));

            var paths = present.Select(snapshot => snapshot.Path).Concat(deleted).Distinct().ToList();
            var known = (await context.Items.Where(row => row.SyncJobId == jobId && EF.Parameter(paths).Contains(row.LocalPath)).ToListAsync(token).ConfigureAwait(false))
                .OrderBy(row => row.CreatedUtc)
                .GroupBy(row => row.LocalPath)
                .ToDictionary(group => group.Key, group => group.First());
            var latest = await ItemSnapshotRows.LoadAsync(context, [.. known.Values.Select(row => row.Id)], SnapshotSource.Local, token).ConfigureAwait(false);

            var batch = new IndexBatch<RelativePath>(context, jobId, known, latest, observedUtc);
            foreach (var snapshot in present) AddPresent(batch, snapshot);
            foreach (var path in deleted) AddDeleted(context, known, latest, path, observedUtc);
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    /// <summary>The items of <paramref name="jobId"/> at any of <paramref name="subtrees"/> or below one; an empty subtree means every item of the job. A sibling that only shares the name prefix (<c>docs2</c> for <c>docs</c>) is not under it. Under SQLite BINARY collation <c>0</c> follows
    /// <c>/</c>, so <c>[subtree/, subtree0)</c> holds exactly the paths starting <c>subtree/</c>; bounding the whole match by <c>[subtree, subtree0)</c> lets each subtree seek the <c>(SyncJobId, LocalPath)</c> index as one range. The subtrees are one JSON parameter, so any number fits.</summary>
    internal static IQueryable<ItemEntity> ItemsUnder(CloudSyncDbContext context, SyncJobId jobId, IReadOnlyCollection<RelativePath> subtrees)
    {
        if (subtrees.Any(subtree => string.IsNullOrEmpty(subtree.Value))) return context.Items.Where(row => row.SyncJobId == jobId);

        var wanted = JsonSerializer.Serialize(subtrees.Select(subtree => subtree.Value));

        return context.Items.FromSql(FormattableStringFactory.Create(
            "SELECT * FROM Items WHERE Id IN (SELECT item.Id FROM json_each({0}) AS wanted CROSS JOIN Items AS item ON item.SyncJobId = {1} "
            + "AND item.LocalPath >= wanted.value AND item.LocalPath < wanted.value || '0' WHERE item.LocalPath = wanted.value OR item.LocalPath >= wanted.value || '/')",
            wanted,
            jobId.Value));
    }

    private static void AddPresent(IndexBatch<RelativePath> batch, LocalSnapshot snapshot)
    {
        var (context, jobId, known, latest, observedUtc) = batch;
        if (!known.TryGetValue(snapshot.Path, out var item))
        {
            item = new ItemEntity { Id = new ItemId(Guid.NewGuid()), SyncJobId = jobId, ItemType = ItemType.File, RemoteItemId = new RemoteItemId(string.Empty), LocalPath = snapshot.Path, CreatedUtc = observedUtc, UpdatedUtc = observedUtc };
            known[snapshot.Path] = item;
            context.Items.Add(item);
        }
        else item.UpdatedUtc = observedUtc;

        ItemSnapshotRows.Observe(context, latest, item, SnapshotSource.Local, new SnapshotObservation(snapshot.Size, snapshot.ModifiedUtc, Option.FromNullable(snapshot.Fingerprint?.Value), Option.FromNullable(snapshot.Identity?.Value), observedUtc));
    }

    private static void AddDeleted(CloudSyncDbContext context, Dictionary<RelativePath, ItemEntity> known, Dictionary<ItemId, ItemSnapshotEntity> latest, RelativePath path, DateTimeOffset observedUtc)
    {
        if (!known.TryGetValue(path, out var item) || !latest.TryGetValue(item.Id, out var last) || last.Size == ILocalObservationStore.DeletedSize) return;

        item.UpdatedUtc = observedUtc;
        ItemSnapshotRows.Observe(context, latest, item, SnapshotSource.Local, new SnapshotObservation(ILocalObservationStore.DeletedSize, last.ModifiedUtc, Option.None<string>(), Option.FromNullable(last.LocalIdentity), observedUtc));
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
