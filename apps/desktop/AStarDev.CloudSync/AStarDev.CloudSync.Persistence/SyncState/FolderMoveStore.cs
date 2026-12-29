using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IFolderMoveStore"/>.</summary>
internal sealed class FolderMoveStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IFolderMoveStore
{
    /// <inheritdoc/>
    public async Task<Result<PendingFolderMoves, StoreError>> ListAsync(SyncJobId syncJobId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await context.PendingFolderMoves.AsNoTracking().Where(row => row.SyncJobId == syncJobId).OrderBy(row => row.Id).ToListAsync(token).ConfigureAwait(false);
            var running = rows.Count > 0 && await context.Operations.AnyAsync(row => row.SyncJobId == syncJobId && row.Status == OperationStatus.Running, token).ConfigureAwait(false);

            return new PendingFolderMoves([.. rows.Select(row => new FolderMove(row.Id, row.FromPath, row.ToPath))], running);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> CompleteAsync(SyncJobId syncJobId, FolderMove move, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var job = BulkSql.Text(syncJobId.Value);
            var rewrite = FolderPathRewrite.Of(move.From, move.To);
            await context.Database.ExecuteSqlAsync($"""
                UPDATE KnownSnapshots SET Path = {rewrite.To} || substr(Path, {rewrite.Suffix})
                WHERE SyncJobId = {job} AND (Path = {rewrite.From} OR (Path >= {rewrite.Below} AND Path < {rewrite.Past}))
                  AND ItemId IN (SELECT Id FROM Items WHERE SyncJobId = {job} AND IsOnDisk AND (LocalPath = {rewrite.From} OR (LocalPath >= {rewrite.Below} AND LocalPath < {rewrite.Past})));
                UPDATE Items SET LocalPath = {rewrite.To} || substr(LocalPath, {rewrite.Suffix})
                WHERE SyncJobId = {job} AND IsOnDisk AND (LocalPath = {rewrite.From} OR (LocalPath >= {rewrite.Below} AND LocalPath < {rewrite.Past}));
                """, token).ConfigureAwait(false);
            await context.PendingFolderMoves.Where(row => row.Id == move.Id).ExecuteDeleteAsync(token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
