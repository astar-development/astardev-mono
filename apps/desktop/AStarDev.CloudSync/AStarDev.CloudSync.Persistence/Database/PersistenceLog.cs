using AStarDev.CloudSync.Errors;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Persistence;

internal static partial class PersistenceLog
{
    [LoggerMessage(EventId = 4000, Level = LogLevel.Warning, Message = "Dropped {Count} telemetry entries because telemetry.db could not be written: {Reason} ({ErrorCode})")]
    internal static partial void TelemetryBatchDropped(ILogger logger, int count, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 4001, Level = LogLevel.Warning, Message = "Telemetry pruning failed and will be retried: {Reason} ({ErrorCode})")]
    internal static partial void TelemetryPruneFailed(ILogger logger, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 4002, Level = LogLevel.Debug, Message = "Pruned {Count} telemetry entries older than {Days} days")]
    internal static partial void TelemetryPruned(ILogger logger, int count, int days);

    [LoggerMessage(EventId = 4003, Level = LogLevel.Information, Message = "Database {Database} is ready and up to date")]
    internal static partial void DatabaseReady(ILogger logger, string database);

    [LoggerMessage(EventId = 4004, Level = LogLevel.Critical, Message = "Database {Database} is corrupt, entering recovery mode and leaving the file untouched: {Reason} ({ErrorCode})")]
    internal static partial void DatabaseCorrupt(ILogger logger, string database, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 4005, Level = LogLevel.Warning, Message = "Operation pruning failed and will be retried: {Reason} ({ErrorCode})")]
    internal static partial void OperationPruneFailed(ILogger logger, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 4006, Level = LogLevel.Debug, Message = "Pruned {Count} completed operations older than {Days} days")]
    internal static partial void OperationsPruned(ILogger logger, int count, int days);

    [LoggerMessage(EventId = 4007, Level = LogLevel.Warning, Message = "Removed item pruning failed and will be retried: {Reason} ({ErrorCode})")]
    internal static partial void RemovedItemPruneFailed(ILogger logger, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 4008, Level = LogLevel.Debug, Message = "Forgot {Count} removed items older than {Days} days")]
    internal static partial void RemovedItemsPruned(ILogger logger, int count, int days);

    [LoggerMessage(EventId = 4009, Level = LogLevel.Information, Message = "Skipped the integrity check of {Database}: the last stop was clean and a check passed at {Passed:u}")]
    internal static partial void IntegrityCheckSkipped(ILogger logger, string database, DateTimeOffset passed);

    [LoggerMessage(EventId = 4010, Level = LogLevel.Information, Message = "Checking the integrity of {Database}, which can take several minutes: the last stop was not clean or no check passed in the last 7 days")]
    internal static partial void IntegrityCheckStarted(ILogger logger, string database);
}
