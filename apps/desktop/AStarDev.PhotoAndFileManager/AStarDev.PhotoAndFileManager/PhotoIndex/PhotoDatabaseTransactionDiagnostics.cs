using System.Data.Common;
using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

internal sealed class PhotoDatabaseTransactionDiagnostics
{
    private static readonly TimeSpan LongWriterLock = TimeSpan.FromMilliseconds(250);

    private readonly ILogger logger;
    private readonly object gate = new();
    private readonly Dictionary<Guid, ActiveTransaction> byTransaction = [];
    private readonly Dictionary<Guid, ActiveTransaction> byContext = [];

    public PhotoDatabaseTransactionDiagnostics(ILogger logger)
    {
        this.logger = logger;
        TransactionInterceptor = new TransactionObserver(this);
        CommandInterceptor = new CommandObserver(this);
    }

    public DbTransactionInterceptor TransactionInterceptor { get; }

    public DbCommandInterceptor CommandInterceptor { get; }

    private void Starting(TransactionStartingEventData eventData)
    {
        if (eventData.Context is not PhotoIndexDbContext context) return;

        string activeWriters;
        lock (gate)
        {
            activeWriters = string.Join(", ", byTransaction.Values
                .Where(transaction => transaction.HasWriterLock || transaction.WriteAttempting)
                .Select(Describe));
        }

        if (activeWriters.Length > 0)
        {
            PhotoDatabaseTransactionLog.WriterContended(logger, context.OperationName, ContextId(context), activeWriters);
        }
    }

    private void Started(TransactionEventData eventData, bool deferred)
    {
        if (eventData.Context is not PhotoIndexDbContext context) return;

        var transaction = new ActiveTransaction(
            eventData.TransactionId,
            context.ContextId.InstanceId,
            context.OperationName,
            Stopwatch.GetTimestamp(),
            deferred);
        lock (gate)
        {
            byTransaction[eventData.TransactionId] = transaction;
            byContext[context.ContextId.InstanceId] = transaction;
        }

        PhotoDatabaseTransactionLog.Started(logger, transaction.Operation, ContextId(context), TransactionId(transaction), deferred ? "deferred" : "immediate");
    }

    private void WriteExecuting(DbCommand command, CommandEventData eventData)
    {
        if (!IsWriteCommand(command.CommandText) || eventData.Context is not PhotoIndexDbContext context) return;

        lock (gate)
        {
            if (!byContext.TryGetValue(context.ContextId.InstanceId, out var transaction) || !transaction.Deferred || transaction.HasWriterLock) return;
            transaction.WriteAttempting = true;
        }
    }

    private void WriteExecuted(DbCommand command, CommandEventData eventData)
    {
        if (!IsWriteCommand(command.CommandText) || eventData.Context is not PhotoIndexDbContext context) return;

        lock (gate)
        {
            if (!byContext.TryGetValue(context.ContextId.InstanceId, out var transaction) || !transaction.Deferred) return;
            if (!transaction.HasWriterLock) transaction.WriterLockTimestamp = Stopwatch.GetTimestamp();
            transaction.HasWriterLock = true;
            transaction.WriteAttempting = false;
        }
    }

    private void WriteFailed(DbCommand command, CommandErrorEventData eventData)
    {
        if (!IsWriteCommand(command.CommandText) || eventData.Context is not PhotoIndexDbContext context) return;

        lock (gate)
        {
            if (byContext.TryGetValue(context.ContextId.InstanceId, out var transaction) && transaction.Deferred)
            {
                transaction.WriteAttempting = false;
            }
        }
    }

    private void Finished(TransactionEndEventData eventData, string outcome, Exception? exception = null)
    {
        ActiveTransaction? transaction;
        lock (gate)
        {
            if (!byTransaction.Remove(eventData.TransactionId, out transaction)) return;
            _ = byContext.Remove(transaction.ContextId);
        }

        var duration = Stopwatch.GetElapsedTime(transaction.StartedTimestamp).TotalMilliseconds;
        var writerLockDuration = transaction.HasWriterLock
            ? Stopwatch.GetElapsedTime(transaction.WriterLockTimestamp).TotalMilliseconds
            : 0;
        var contextId = transaction.ContextId.ToString("N");
        var transactionId = TransactionId(transaction);

        PhotoDatabaseTransactionLog.Completed(logger, transaction.Operation, contextId, transactionId, outcome, duration, writerLockDuration);

        if (transaction.HasWriterLock && Stopwatch.GetElapsedTime(transaction.WriterLockTimestamp) >= LongWriterLock)
        {
            PhotoDatabaseTransactionLog.LongWriterLock(logger, transaction.Operation, contextId, transactionId, writerLockDuration);
        }

        if (exception is not null)
        {
            var rootException = exception.GetBaseException();
            var reason = rootException is SqliteException sqliteException
                ? $"SQLite error {sqliteException.SqliteErrorCode}/{sqliteException.SqliteExtendedErrorCode}"
                : "Transaction operation failed";
            PhotoDatabaseTransactionLog.Failed(logger, transaction.Operation, contextId, transactionId, rootException.GetType().Name, reason);
        }
    }

    private static bool IsWriteCommand(string commandText)
    {
        var statement = commandText.AsSpan().TrimStart();
        var separator = statement.IndexOfAny(" \r\n\t(".AsSpan());
        var verb = separator < 0 ? statement : statement[..separator];

        return verb.Equals("INSERT", StringComparison.OrdinalIgnoreCase)
            || verb.Equals("UPDATE", StringComparison.OrdinalIgnoreCase)
            || verb.Equals("DELETE", StringComparison.OrdinalIgnoreCase)
            || verb.Equals("REPLACE", StringComparison.OrdinalIgnoreCase);
    }

    private static string ContextId(PhotoIndexDbContext context) => context.ContextId.InstanceId.ToString("N");

    private static string TransactionId(ActiveTransaction transaction) => transaction.Id.ToString("N");

    private static string Describe(ActiveTransaction transaction)
    {
        var activeMilliseconds = Stopwatch.GetElapsedTime(transaction.StartedTimestamp).TotalMilliseconds;
        var writerLockMilliseconds = transaction.HasWriterLock
            ? Stopwatch.GetElapsedTime(transaction.WriterLockTimestamp).TotalMilliseconds
            : 0;

        return $"{transaction.Operation} (context {transaction.ContextId:N}, transaction {transaction.Id:N}, active {activeMilliseconds:F0} ms, writer lock {writerLockMilliseconds:F0} ms{(transaction.WriteAttempting ? ", write pending" : string.Empty)})";
    }

    private sealed class ActiveTransaction(Guid id, Guid contextId, string operation, long startedTimestamp, bool deferred)
    {
        public Guid Id { get; } = id;

        public Guid ContextId { get; } = contextId;

        public string Operation { get; } = operation;

        public long StartedTimestamp { get; } = startedTimestamp;

        public bool Deferred { get; } = deferred;

        public bool HasWriterLock { get; set; } = !deferred;

        public bool WriteAttempting { get; set; }

        public long WriterLockTimestamp { get; set; } = !deferred ? startedTimestamp : 0;
    }

    private sealed class TransactionObserver(PhotoDatabaseTransactionDiagnostics diagnostics) : DbTransactionInterceptor
    {
        public override InterceptionResult<DbTransaction> TransactionStarting(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result)
        {
            diagnostics.Starting(eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<DbTransaction>> TransactionStartingAsync(
            DbConnection connection,
            TransactionStartingEventData eventData,
            InterceptionResult<DbTransaction> result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.Starting(eventData);
            return ValueTask.FromResult(result);
        }

        public override DbTransaction TransactionStarted(DbConnection connection, TransactionEndEventData eventData, DbTransaction result)
        {
            diagnostics.Started(eventData, deferred: false);
            return result;
        }

        public override ValueTask<DbTransaction> TransactionStartedAsync(
            DbConnection connection,
            TransactionEndEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.Started(eventData, deferred: false);
            return ValueTask.FromResult(result);
        }

        public override DbTransaction TransactionUsed(DbConnection connection, TransactionEventData eventData, DbTransaction result)
        {
            diagnostics.Started(eventData, eventData.Context is PhotoIndexDbContext context && context.UsesDeferredTransaction);
            return result;
        }

        public override ValueTask<DbTransaction> TransactionUsedAsync(
            DbConnection connection,
            TransactionEventData eventData,
            DbTransaction result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.Started(eventData, eventData.Context is PhotoIndexDbContext context && context.UsesDeferredTransaction);
            return ValueTask.FromResult(result);
        }

        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData)
            => diagnostics.Finished(eventData, "committed");

        public override Task TransactionCommittedAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            diagnostics.Finished(eventData, "committed");
            return Task.CompletedTask;
        }

        public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData)
            => diagnostics.Finished(eventData, "rolled back");

        public override Task TransactionRolledBackAsync(
            DbTransaction transaction,
            TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            diagnostics.Finished(eventData, "rolled back");
            return Task.CompletedTask;
        }

        public override void TransactionFailed(DbTransaction transaction, TransactionErrorEventData eventData)
            => diagnostics.Finished(eventData, "failed", eventData.Exception);

        public override Task TransactionFailedAsync(
            DbTransaction transaction,
            TransactionErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            diagnostics.Finished(eventData, "failed", eventData.Exception);
            return Task.CompletedTask;
        }
    }

    private sealed class CommandObserver(PhotoDatabaseTransactionDiagnostics diagnostics) : DbCommandInterceptor
    {
        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result)
        {
            diagnostics.WriteExecuting(command, eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteExecuting(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override int NonQueryExecuted(DbCommand command, CommandExecutedEventData eventData, int result)
        {
            diagnostics.WriteExecuted(command, eventData);
            return result;
        }

        public override ValueTask<int> NonQueryExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            int result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteExecuted(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result)
        {
            diagnostics.WriteExecuting(command, eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteExecuting(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override DbDataReader ReaderExecuted(DbCommand command, CommandExecutedEventData eventData, DbDataReader result)
        {
            diagnostics.WriteExecuted(command, eventData);
            return result;
        }

        public override ValueTask<DbDataReader> ReaderExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            DbDataReader result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteExecuted(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result)
        {
            diagnostics.WriteExecuting(command, eventData);
            return result;
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command,
            CommandEventData eventData,
            InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteExecuting(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
        {
            diagnostics.WriteExecuted(command, eventData);
            return result;
        }

        public override ValueTask<object?> ScalarExecutedAsync(
            DbCommand command,
            CommandExecutedEventData eventData,
            object? result,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteExecuted(command, eventData);
            return ValueTask.FromResult(result);
        }

        public override void CommandFailed(DbCommand command, CommandErrorEventData eventData)
            => diagnostics.WriteFailed(command, eventData);

        public override Task CommandFailedAsync(
            DbCommand command,
            CommandErrorEventData eventData,
            CancellationToken cancellationToken = default)
        {
            diagnostics.WriteFailed(command, eventData);
            return Task.CompletedTask;
        }
    }
}

internal static partial class PhotoDatabaseTransactionLog
{
    [LoggerMessage(EventId = 220, Level = LogLevel.Debug, Message = "Photo database transaction started: {Operation}; context {ContextId}; transaction {TransactionId}; mode {Mode}")]
    public static partial void Started(ILogger logger, string operation, string contextId, string transactionId, string mode);

    [LoggerMessage(EventId = 221, Level = LogLevel.Debug, Message = "Photo database transaction contention: {Operation} (context {ContextId}) started while writer activity was active: {ActiveWriters}")]
    public static partial void WriterContended(ILogger logger, string operation, string contextId, string activeWriters);

    [LoggerMessage(EventId = 222, Level = LogLevel.Information, Message = "Photo database transaction completed: {Operation}; context {ContextId}; transaction {TransactionId}; outcome {Outcome}; duration {DurationMilliseconds} ms; writer lock {WriterLockMilliseconds} ms")]
    public static partial void Completed(ILogger logger, string operation, string contextId, string transactionId, string outcome, double durationMilliseconds, double writerLockMilliseconds);

    [LoggerMessage(EventId = 223, Level = LogLevel.Debug, Message = "Photo database writer lock held for {WriterLockMilliseconds} ms by {Operation} (context {ContextId}); transaction {TransactionId}")]
    public static partial void LongWriterLock(ILogger logger, string operation, string contextId, string transactionId, double writerLockMilliseconds);

    [LoggerMessage(EventId = 224, Level = LogLevel.Debug, Message = "Photo database transaction failed: {Operation}; context {ContextId}; transaction {TransactionId}; exception {ExceptionType}; {Reason}")]
    public static partial void Failed(ILogger logger, string operation, string contextId, string transactionId, string exceptionType, string reason);
}
