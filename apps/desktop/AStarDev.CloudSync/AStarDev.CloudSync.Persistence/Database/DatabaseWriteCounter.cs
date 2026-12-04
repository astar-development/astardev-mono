using System.Data.Common;
using AStarDev.CloudSync.Ports;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Counts the writes committed through <see cref="CloudSyncDbContext"/>: a transaction when it commits, a write outside one once it has run, since it commits on its own.</summary>
/// <remarks>A command is a write unless its text starts with <c>SELECT</c> or <c>PRAGMA</c>, so a doubtful command counts and costs a poller one extra read rather than a missed change. A write outside a transaction that reports no changed row, such as a claim that found nothing due, does not count.
/// A write returning rows is counted when its reader is disposed, because it commits only then. A transaction of a context marked <see cref="CloudSyncDbContext.WritesNoPlanInput"/> moves <see cref="IDatabaseWrites.Version"/> only.</remarks>
internal sealed class DatabaseWriteCounter : IDatabaseWrites, IPlanInputVersion, IDbCommandInterceptor, IDbTransactionInterceptor
{
    private long version;
    private long planInputs;

    /// <inheritdoc/>
    long IDatabaseWrites.Version => Interlocked.Read(ref version);

    /// <inheritdoc/>
    long IPlanInputVersion.Version => Interlocked.Read(ref planInputs);

    /// <inheritdoc/>
    public InterceptionResult DataReaderDisposing(DbCommand command, DataReaderDisposingEventData eventData, InterceptionResult result)
    {
        CountAutocommit(command, eventData.RecordsAffected);

        return result;
    }

    /// <inheritdoc/>
    public int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
    {
        CountAutocommit(command, result);

        return result;
    }

    /// <inheritdoc/>
    public ValueTask<int> NonQueryExecutedAsync(DbCommand command, CommandExecutedEventData eventData, int result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(NonQueryExecuted(command, eventData, result));

    /// <inheritdoc/>
    public object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        CountAutocommit(command, -1);

        return result;
    }

    /// <inheritdoc/>
    public ValueTask<object?> ScalarExecutedAsync(DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
        => ValueTask.FromResult(ScalarExecuted(command, eventData, result));

    /// <inheritdoc/>
    public void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) => Count(eventData.Context is CloudSyncDbContext { WritesNoPlanInput: true });

    /// <inheritdoc/>
    public Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData, CancellationToken cancellationToken = default)
    {
        TransactionCommitted(transaction, eventData);

        return Task.CompletedTask;
    }

    private void CountAutocommit(DbCommand command, int changedRows)
    {
        if (changedRows != 0 && command.Transaction is null && IsWrite(command.CommandText)) Count(false);
    }

    private void Count(bool writesNoPlanInput)
    {
        if (!writesNoPlanInput) Interlocked.Increment(ref planInputs);

        Interlocked.Increment(ref version);
    }

    private static bool IsWrite(string sql)
    {
        var text = sql.TrimStart();

        return !text.StartsWith("SELECT", StringComparison.OrdinalIgnoreCase) && !text.StartsWith("PRAGMA", StringComparison.OrdinalIgnoreCase);
    }
}
