using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IPlanStore"/>. One context and one transaction per batch, so a batch costs one commit and a failure or crash leaves none of it written.</summary>
internal sealed class PlanStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IPlanStore
{
    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<ConflictId>, StoreError>> SaveAsync(PlanBatch batch, CancellationToken cancellationToken)
    {
        if (batch.IsEmpty) return new Ok<IReadOnlyList<ConflictId>, StoreError>([]);

        var outcome = await Try.RunAsync(token => WriteAsync(batch, token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    private async Task<Result<IReadOnlyList<ConflictId>, StoreError>> WriteAsync(PlanBatch batch, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        if (NeedsJob(batch) && !await context.SyncJobs.AnyAsync(job => job.Id == batch.JobId, cancellationToken).ConfigureAwait(false)) return new Fail<IReadOnlyList<ConflictId>, StoreError>(new SyncJobNotFound(batch.JobId));

        if (batch.Forgotten.Count > 0) await KnownSnapshotStore.RemoveBaselinesAndRowsAsync(context, batch.JobId, batch.Forgotten, cancellationToken).ConfigureAwait(false);
        await StageAndQueueAsync(context, batch, cancellationToken).ConfigureAwait(false);
        var stored = await AddConflictsAsync(context, batch.Conflicts, cancellationToken).ConfigureAwait(false);
        // Rolling back a batch that changed nothing keeps the write version still, so a waiting conflict does not force a new plan every cycle.
        if (batch.Forgotten.Count == 0 && batch.Work.Count == 0 && stored.Count == 0) return new Ok<IReadOnlyList<ConflictId>, StoreError>(stored);

        await context.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);

        return new Ok<IReadOnlyList<ConflictId>, StoreError>(stored);
    }

    private static bool NeedsJob(PlanBatch batch) => batch.Work.Count > 0 || batch.Conflicts.Count > 0;

    private static async Task StageAndQueueAsync(CloudSyncDbContext context, PlanBatch batch, CancellationToken cancellationToken)
    {
        if (batch.Work.Count == 0) return;

        var staged = batch.Work.Select(work => KnownSnapshotStore.ToStaged(batch.JobId, work.Operations[^1].Id, work.Operations[^1].ItemId, work.Target)).ToList();
        var operationIds = staged.Select(row => row.OperationId).ToList();
        await context.StagedKnownSnapshots.Where(row => operationIds.Contains(row.OperationId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
        context.StagedKnownSnapshots.AddRange(staged);
        context.Operations.AddRange(batch.Work.SelectMany(work => work.Operations).Select(OperationEntity.From));
    }

    private static async Task<IReadOnlyList<ConflictId>> AddConflictsAsync(CloudSyncDbContext context, IReadOnlyList<PlannedConflict> conflicts, CancellationToken cancellationToken)
    {
        if (conflicts.Count == 0) return [];

        var items = conflicts.Select(planned => planned.Conflict.ItemId).Distinct().ToList();
        var waiting = await context.Conflicts.AsNoTracking()
            .Where(row => items.Contains(row.ItemId) && (row.Status == ConflictStatus.Open || row.Status == ConflictStatus.Deferred))
            .Select(row => new { row.ItemId, row.Type })
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        var taken = waiting.Select(row => (row.ItemId, row.Type)).ToHashSet();
        var stored = conflicts.Where(planned => taken.Add((planned.Conflict.ItemId, planned.Conflict.Type))).ToList();
        context.Conflicts.AddRange(stored.Select(planned => ConflictEntity.From(planned.Conflict)));
        context.EventJournal.AddRange(stored.Select(planned => JournalEntryEntity.From(planned.Detected)));

        return [.. stored.Select(planned => planned.Conflict.Id)];
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);
}
