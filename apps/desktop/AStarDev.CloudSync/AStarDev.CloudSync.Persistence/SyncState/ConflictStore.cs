using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IConflictStore"/>. Each call uses its own short-lived context.</summary>
internal sealed class ConflictStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IConflictStore
{
    /// <inheritdoc/>
    public async Task<Result<bool, StoreError>> AddAsync(Conflict conflict, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<bool, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            if (!await context.SyncJobs.AnyAsync(job => job.Id == conflict.SyncJobId, token).ConfigureAwait(false)) return new Fail<bool, StoreError>(new SyncJobNotFound(conflict.SyncJobId));

            var type = conflict.Type;
            var open = await context.Conflicts.AnyAsync(row => row.ItemId == conflict.ItemId && row.Type == type && (row.Status == ConflictStatus.Open || row.Status == ConflictStatus.Deferred), token).ConfigureAwait(false);
            if (open) return new Ok<bool, StoreError>(false);

            context.Conflicts.Add(ConflictEntity.From(conflict));
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return new Ok<bool, StoreError>(true);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Conflict>, StoreError>> ListOpenAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<IReadOnlyList<Conflict>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await context.Conflicts.AsNoTracking().Where(row => row.SyncJobId == jobId && (row.Status == ConflictStatus.Open || row.Status == ConflictStatus.Deferred)).ToListAsync(token).ConfigureAwait(false);

            return [.. rows.OrderBy(row => row.CreatedUtc).Select(row => row.ToConflict())];
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Page<Conflict>, StoreError>> PageOpenAsync(SyncJobId jobId, int skip, int take, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Page<Conflict>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var waiting = context.Conflicts.AsNoTracking().Where(row => row.SyncJobId == jobId && (row.Status == ConflictStatus.Open || row.Status == ConflictStatus.Deferred));
            var total = await waiting.CountAsync(token).ConfigureAwait(false);
            var rows = await waiting.OrderBy(row => row.CreatedUtc).ThenBy(row => row.Id).Skip(skip).Take(take).ToListAsync(token).ConfigureAwait(false);

            return new Page<Conflict>(total, [.. rows.Select(row => row.ToConflict())]);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<Conflict, StoreError>> GetAsync(ConflictId id, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<Conflict, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var row = await context.Conflicts.AsNoTracking().FirstOrDefaultAsync(entity => entity.Id == id, token).ConfigureAwait(false);

            return row is null ? new Fail<Conflict, StoreError>(new ConflictNotFound(id)) : new Ok<Conflict, StoreError>(row.ToConflict());
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> UpdateStatusAsync(ConflictId id, ConflictStatus status, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<Unit, StoreError>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var row = await context.Conflicts.FirstOrDefaultAsync(entity => entity.Id == id, token).ConfigureAwait(false);
            if (row is null) return new Fail<Unit, StoreError>(new ConflictNotFound(id));

            row.Status = status;
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> RemoveAsync(ConflictId id, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await context.Conflicts.Where(row => row.Id == id).ExecuteDeleteAsync(token).ConfigureAwait(false);

            return Unit.Instance;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    /// <inheritdoc/>
    public async Task<Result<int, StoreError>> CountOpenAsync(CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await context.Conflicts.AsNoTracking().CountAsync(row => row.Status == ConflictStatus.Open || row.Status == ConflictStatus.Deferred, token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
