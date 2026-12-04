using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IRemovedFolderStore"/>.</summary>
internal sealed class RemovedFolderStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IRemovedFolderStore
{
    private static readonly RemoteItemId unlinked = new(string.Empty);

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<RemovedFolder>, StoreError>> ListAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<RemovedFolder>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var paths = await context.RemovedFolders.AsNoTracking().Where(row => row.SyncJobId == syncJobId).Select(row => row.Path).ToListAsync(token).ConfigureAwait(false);
            if (paths.Count == 0) return [];

            var busy = await FoldersHoldingWorkAsync(context, syncJobId, token).ConfigureAwait(false);
            var remote = (await context.Items.AsNoTracking()
                .Where(row => row.SyncJobId == syncJobId && row.ItemType == ItemType.Folder && row.RemoteItemId != unlinked && EF.Parameter(paths).Contains(row.LocalPath))
                .Select(row => row.LocalPath).ToListAsync(token).ConfigureAwait(false)).ToHashSet();

            return [.. paths.Select(path => new RemovedFolder(path, busy.Contains(path.Value), remote.Contains(path)))];
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> ForgetAsync(SyncJobId syncJobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await context.RemovedFolders.Where(row => row.SyncJobId == syncJobId && EF.Parameter(paths).Contains(row.Path)).ExecuteDeleteAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <summary>Every path at or above an item with unfinished work, by where the item sits and where its baseline says it sat, since an operation can outlive the item row. One statement, so a conflict being turned into operations is seen as one or the other.</summary>
    private static async Task<HashSet<string>> FoldersHoldingWorkAsync(CloudSyncDbContext context, SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        var working = context.Operations.Where(row => row.SyncJobId == syncJobId && row.Status != OperationStatus.Completed).Select(row => row.ItemId)
            .Union(context.Conflicts.Where(row => row.SyncJobId == syncJobId && (row.Status == ConflictStatus.Open || row.Status == ConflictStatus.Deferred)).Select(row => row.ItemId));
        var paths = context.Items.Where(row => working.Contains(row.Id)).Select(row => row.LocalPath)
            .Union(context.KnownSnapshots.Where(row => working.Contains(row.ItemId)).Select(row => row.Path));
        var folders = new HashSet<string>(StringComparer.Ordinal);

        await foreach (var path in paths.AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
        {
            for (var current = path.Value; current.Length > 0 && folders.Add(current); current = current[..Math.Max(current.LastIndexOf('/'), 0)]) { }
        }

        return folders;
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
