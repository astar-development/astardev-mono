using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IOperationStore"/>. Each call uses its own short-lived context. A claim is one SQL statement, so SQLite serialises concurrent claims and neither the per-item lock nor the per-account limit can be raced. Each job's best candidate is found through its
/// own index range, so an account at its limit costs no scan of its backlog. The queue is counted once per write version and every count is answered from that read.</summary>
internal sealed class OperationStore(IDbContextFactory<CloudSyncDbContext> contextFactory, TimeProvider timeProvider, IDatabaseWrites writes) : IOperationStore, IOperationQueuePruner
{
    private const string PathContains = "path_contains";
    private const string SelectWhere = "SELECT o.* FROM Operations AS o WHERE ";

    // The path matched is the one the history shows: the file's own path while either side is seen, else its baseline's.
    private const string MatchingNewestFirst = """
         IN (SELECT value FROM json_each({0}))
          AND ({1} = '' OR path_contains(COALESCE(
                (SELECT i.LocalPath FROM Items AS i
                 WHERE i.Id = o.ItemId AND i.SyncJobId = o.SyncJobId AND i.ItemType = 'File'
                   AND EXISTS (SELECT 1 FROM ItemSnapshots AS s WHERE s.ItemId = i.Id AND ((s.SnapshotSource = 'Local' AND s.Size <> {3}) OR (s.SnapshotSource = 'Remote' AND i.RemoteItemId <> '')))),
                (SELECT k.Path FROM KnownSnapshots AS k WHERE k.ItemId = o.ItemId AND k.SyncJobId = o.SyncJobId),
                ''), {1}))
        ORDER BY COALESCE(o.FinishedUtc, o.CreatedUtc) DESC, o.Priority
        LIMIT {2}
        """;

    private const string WalkFinishOrder = SelectWhere + "+o.Status" + MatchingNewestFirst;
    private const string SeekByStatus = SelectWhere + "o.Status" + MatchingNewestFirst;

    private volatile Counted? counted;

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> EnqueueAsync(Operation operation, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            if (!await context.SyncJobs.AnyAsync(job => job.Id == operation.SyncJobId, token).ConfigureAwait(false)) return new Fail<Unit, StoreError>(new SyncJobNotFound(operation.SyncJobId));

            context.Operations.Add(OperationEntity.From(operation));
            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Operation>, StoreError>> ClaimNextAsync(DateTimeOffset nowUtc, int limit, CancellationToken cancellationToken)
    {
        return await RunStoreAsync<IReadOnlyList<Operation>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var due = UtcTicksConverter.ToStored(nowUtc);
            var claimed = new List<Operation>();
            while (claimed.Count < limit)
            {
                var rows = await context.Operations.FromSql($"""
                    UPDATE Operations SET Status = 'Running', Attempts = Attempts + 1
                    WHERE Id = (
                        SELECT chosen.Id FROM (
                            SELECT (
                                SELECT candidate.Id FROM Operations AS candidate
                                WHERE candidate.SyncJobId = job.Id AND candidate.Status = 'Pending' AND candidate.NextAttemptUtc <= {due}
                                  AND NOT EXISTS (SELECT 1 FROM Operations AS running WHERE running.ItemId = candidate.ItemId AND running.Status = 'Running')
                                  AND NOT EXISTS (SELECT 1 FROM PendingFolderMoves AS owed WHERE owed.SyncJobId = job.Id)
                                ORDER BY candidate.Priority, candidate.CreatedUtc
                                LIMIT 1) AS Id,
                              (SELECT COUNT(*) FROM Operations AS busy JOIN SyncJobs AS busyJob ON busyJob.Id = busy.SyncJobId
                               WHERE busy.Status = 'Running' AND busyJob.AccountId = job.AccountId) AS Running,
                              account.MaxConcurrentOperations AS AccountLimit
                            FROM SyncJobs AS job
                            JOIN Accounts AS account ON account.Id = job.AccountId) AS best
                        JOIN Operations AS chosen ON chosen.Id = best.Id
                        WHERE best.Running < best.AccountLimit
                        ORDER BY best.Running, chosen.Priority, chosen.CreatedUtc
                        LIMIT 1)
                    RETURNING *
                    """).AsNoTracking().ToListAsync(token).ConfigureAwait(false);
                if (rows.Count == 0) break;

                claimed.Add(rows[0].ToOperation());
            }

            return claimed;
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> CompleteAsync(OperationId id, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            DateTimeOffset? finished = timeProvider.GetUtcNow();
            var changed = await context.Operations.Where(row => row.Id == id && row.Status == OperationStatus.Running)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.Completed).SetProperty(row => row.FinishedUtc, finished), token).ConfigureAwait(false);

            return changed == 0 ? new Fail<Unit, StoreError>(new OperationNotRunning(id)) : new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> FailAsync(OperationId id, string error, DateTimeOffset? retryAtUtc, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var running = context.Operations.Where(row => row.Id == id && row.Status == OperationStatus.Running);
            DateTimeOffset? finished = timeProvider.GetUtcNow();
            var changed = retryAtUtc is { } retryAt
                ? await running.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.Pending).SetProperty(row => row.LastError, error).SetProperty(row => row.NextAttemptUtc, retryAt.ToUniversalTime()), token).ConfigureAwait(false)
                : await running.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.DeadLetter).SetProperty(row => row.LastError, error).SetProperty(row => row.FinishedUtc, finished), token).ConfigureAwait(false);

            return changed == 0 ? new Fail<Unit, StoreError>(new OperationNotRunning(id)) : new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> ThrottleAsync(OperationId id, string error, DateTimeOffset retryAtUtc, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var retryAt = retryAtUtc.ToUniversalTime();
            var running = context.Operations.Where(row => row.Id == id && row.Status == OperationStatus.Running);
            var accountJobs = context.SyncJobs
                .Where(job => running.Join(context.SyncJobs, row => row.SyncJobId, own => own.Id, (_, own) => own.AccountId).Contains(job.AccountId))
                .Select(job => job.Id);
            var held = await context.Operations.Where(row => row.Status == OperationStatus.Pending && row.NextAttemptUtc < retryAt && accountJobs.Contains(row.SyncJobId))
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.NextAttemptUtc, retryAt), token).ConfigureAwait(false);
            var changed = await running
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.Pending)
                    .SetProperty(row => row.Attempts, row => Math.Max(row.Attempts - 1, 0))
                    .SetProperty(row => row.LastError, error)
                    .SetProperty(row => row.NextAttemptUtc, retryAt), token).ConfigureAwait(false);
            if (changed == 0) return new Fail<Unit, StoreError>(new OperationNotRunning(id));

            await transaction.CommitAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Page<Operation>, StoreError>> ListDeadLettersAsync(int skip, int take, CancellationToken cancellationToken)
    {
        return await RunStoreAsync<Page<Operation>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var deadLetters = context.Operations.AsNoTracking().Where(row => row.Status == OperationStatus.DeadLetter);
            var total = await deadLetters.CountAsync(token).ConfigureAwait(false);
            var rows = await deadLetters.OrderBy(row => row.Priority).ThenBy(row => row.CreatedUtc).ThenBy(row => row.Id).Skip(skip).Take(take).ToListAsync(token).ConfigureAwait(false);

            return new Page<Operation>(total, [.. rows.Select(row => row.ToOperation())]);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> RequeueDeadLetterAsync(OperationId id, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var changed = await context.Operations.Where(row => row.Id == id && row.Status == OperationStatus.DeadLetter)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.Pending).SetProperty(row => row.Attempts, 0).SetProperty(row => row.FinishedUtc, (DateTimeOffset?)null), token).ConfigureAwait(false);

            return changed == 0 ? new Fail<Unit, StoreError>(new OperationNotDeadLettered(id)) : new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, StoreError>> DiscardDeadLetterAsync(OperationId id, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var changed = await DiscardWithStagedBaselinesAsync(context, context.Operations.Where(row => row.Id == id && row.Status == OperationStatus.DeadLetter), token).ConfigureAwait(false);
            if (changed == 0) return new Fail<Unit, StoreError>(new OperationNotDeadLettered(id));

            await transaction.CommitAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public Task<Result<Unit, StoreError>> RequeueAllDeadLettersAsync(int expectedTotal, CancellationToken cancellationToken)
        => ChangeAllDeadLettersAsync(expectedTotal, (_, deadLetters, token) =>
            deadLetters.ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.Pending).SetProperty(row => row.Attempts, 0).SetProperty(row => row.FinishedUtc, (DateTimeOffset?)null), token), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, StoreError>> DiscardAllDeadLettersAsync(int expectedTotal, CancellationToken cancellationToken)
        => ChangeAllDeadLettersAsync(expectedTotal, DiscardWithStagedBaselinesAsync, cancellationToken);

    private async Task<Result<Unit, StoreError>> ChangeAllDeadLettersAsync(int expectedTotal, Func<CloudSyncDbContext, IQueryable<OperationEntity>, CancellationToken, Task<int>> change, CancellationToken cancellationToken)
    {
        return await RunStoreResultAsync<Unit>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var changed = await change(context, context.Operations.Where(row => row.Status == OperationStatus.DeadLetter), token).ConfigureAwait(false);
            if (changed != expectedTotal) return new Fail<Unit, StoreError>(new DeadLetterCountChanged(expectedTotal, changed));

            await transaction.CommitAsync(token).ConfigureAwait(false);

            return new Ok<Unit, StoreError>(Unit.Instance);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<int, StoreError>> RequeueRunningAsync(string reason, CancellationToken cancellationToken)
    {
        return await RunStoreAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await context.Operations.Where(row => row.Status == OperationStatus.Running)
                .ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Status, OperationStatus.Pending).SetProperty(row => row.LastError, reason), token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyDictionary<OperationStatus, int>, StoreError>> CountByStatusAsync(CancellationToken cancellationToken)
        => (await CountByJobAndStatusAsync(cancellationToken).ConfigureAwait(false)).Map(OperationCounts.ByStatus);

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Operation>, StoreError>> ListAsync(CancellationToken cancellationToken)
    {
        return await RunStoreAsync<IReadOnlyList<Operation>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await context.Operations.AsNoTracking().OrderBy(row => row.Priority).ThenBy(row => row.CreatedUtc).ToListAsync(token).ConfigureAwait(false);

            return [.. rows.Select(row => row.ToOperation())];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Operation>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<OperationStatus> statuses, CancellationToken cancellationToken)
    {
        return await RunStoreAsync<IReadOnlyList<Operation>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await context.Operations.AsNoTracking().Where(row => row.SyncJobId == jobId && statuses.Contains(row.Status)).OrderBy(row => row.Priority).ThenBy(row => row.CreatedUtc).ToListAsync(token).ConfigureAwait(false);

            return [.. rows.Select(row => row.ToOperation())];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<ItemId>, StoreError>> ListItemIdsAsync(SyncJobId jobId, IReadOnlyCollection<OperationStatus> statuses, CancellationToken cancellationToken)
    {
        return await RunStoreAsync<IReadOnlyList<ItemId>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await context.Operations.AsNoTracking().Where(row => row.SyncJobId == jobId && statuses.Contains(row.Status)).Select(row => row.ItemId).Distinct().ToListAsync(token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<bool, StoreError>> HasAnyAsync(SyncJobId jobId, CancellationToken cancellationToken)
    {
        return await RunStoreAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await context.Operations.AnyAsync(row => row.SyncJobId == jobId, token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Operation>, StoreError>> ListNewestAsync(IReadOnlyCollection<OperationStatus> statuses, int take, CancellationToken cancellationToken)
    {
        return await RunStoreAsync<IReadOnlyList<Operation>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await context.Operations.AsNoTracking().Where(row => statuses.Contains(row.Status)).OrderByDescending(row => row.CreatedUtc).ThenBy(row => row.Priority).Take(Math.Max(take, 0)).ToListAsync(token).ConfigureAwait(false);

            return [.. rows.Select(row => row.ToOperation())];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<Option<DateTimeOffset>, StoreError>> LatestCreatedUtcAsync(CancellationToken cancellationToken)
    {
        return await RunStoreAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return Option.FromNullable(await NewestCreated(context).FirstOrDefaultAsync(token).ConfigureAwait(false));
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyList<Operation>, StoreError>> ListLatestFinishedAsync(IReadOnlyCollection<OperationStatus> statuses, string pathText, int take, CancellationToken cancellationToken)
    {
        return await RunStoreAsync<IReadOnlyList<Operation>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await LatestFinished(context, statuses, pathText, take).ToListAsync(token).ConfigureAwait(false);

            return [.. rows.Select(row => row.ToOperation())];
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>The creation time of the newest operation, read from the <c>CreatedUtc</c> index alone.</summary>
    internal static IQueryable<DateTimeOffset?> NewestCreated(CloudSyncDbContext context)
        => context.Operations.AsNoTracking().OrderByDescending(row => row.CreatedUtc).Select(row => (DateTimeOffset?)row.CreatedUtc).Take(1);

    /// <summary>
    /// The query behind <see cref="ListLatestFinishedAsync"/>. Completed operations are most of a long history, so a list that includes them walks the finish-time index and stops at <paramref name="take"/>;
    /// the unary plus stops SQLite preferring the status index, which would read and sort every row. Other statuses are rare and are sought by status.
    /// </summary>
    internal static IQueryable<OperationEntity> LatestFinished(CloudSyncDbContext context, IReadOnlyCollection<OperationStatus> statuses, string pathText, int take)
    {
        // SQLite's LIKE folds only ASCII letters, so the comparison is done by .NET.
        ((SqliteConnection)context.Database.GetDbConnection()).CreateFunction(PathContains, (string path, string text) => path.Contains(text, StringComparison.OrdinalIgnoreCase), isDeterministic: true);
        var wanted = JsonSerializer.Serialize(statuses.Select(status => status.ToString()));

        return context.Operations.FromSqlRaw(statuses.Contains(OperationStatus.Completed) ? WalkFinishOrder : SeekByStatus, wanted, pathText, Math.Max(take, 0), ILocalObservationStore.DeletedSize).AsNoTracking();
    }

    /// <inheritdoc/>
    public async Task<Result<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError>> CountByJobAndStatusAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        // Read before counting: a write during the count leaves the entry behind the version, so the next call counts again.
        var version = writes.Version;
        if (counted is { } last && last.Version == version) return new Ok<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError>(last.ByJob);

        var read = await RunStoreAsync<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>>(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var rows = await context.Operations.AsNoTracking().GroupBy(row => new { row.SyncJobId, row.Status }).Select(group => new { group.Key.SyncJobId, group.Key.Status, Count = group.Count() }).ToListAsync(token).ConfigureAwait(false);

            return rows.GroupBy(row => row.SyncJobId).ToDictionary(job => job.Key, job => (IReadOnlyDictionary<OperationStatus, int>)job.ToDictionary(row => row.Status, row => row.Count));
        }, cancellationToken).ConfigureAwait(false);
        if (read is Ok<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError> ok) counted = new Counted(version, ok.Value);

        return read;
    }

    /// <inheritdoc/>
    public async Task<Result<int, StoreError>> PruneCompletedAsync(DateTimeOffset createdBeforeUtc, CancellationToken cancellationToken)
    {
        return await RunStoreAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            var cutoff = createdBeforeUtc.ToUniversalTime();

            return await context.Operations.Where(row => row.Status == OperationStatus.Completed && row.CreatedUtc < cutoff).ExecuteDeleteAsync(token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<Result<int, StoreError>> DiscardPendingInSubtreeAsync(SyncJobId jobId, RelativePath subtree, CancellationToken cancellationToken)
    {
        return await RunStoreAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var path = subtree.Value;
            var descendantPrefix = $"{path}/";
            var discarded = context.Operations.FromSql($"""
                SELECT * FROM Operations
                WHERE SyncJobId = {jobId.Value}
                  AND Status = {nameof(OperationStatus.Pending)}
                  AND ItemId IN (
                      SELECT Id FROM Items
                      WHERE SyncJobId = {jobId.Value}
                        AND ({path} = '' OR LocalPath = {path} OR substr(LocalPath, 1, length({descendantPrefix})) = {descendantPrefix})
                  )
                """);
            var count = await DiscardWithStagedBaselinesAsync(context, discarded, token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);

            return count;
        }, cancellationToken).ConfigureAwait(false);
    }

    // The staged baselines go first, because they are found through the operation rows. Call inside a transaction.
    private static async Task<int> DiscardWithStagedBaselinesAsync(CloudSyncDbContext context, IQueryable<OperationEntity> discarded, CancellationToken cancellationToken)
    {
        await context.StagedKnownSnapshots.Where(row => discarded.Select(operation => operation.Id).Contains(row.OperationId)).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);

        return await discarded.ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<T, StoreError>> RunStoreAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(action, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure);
    }

    private static async Task<Result<T, StoreError>> RunStoreResultAsync<T>(Func<CancellationToken, Task<Result<T, StoreError>>> action, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync<Result<T, StoreError>>(action, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(ToStorageFailure).Bind(static result => result);
    }

    private static StoreError ToStorageFailure(Exception exception) => new StorageFailed(exception.Message);

    private sealed record Counted(long Version, IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> ByJob);
}
