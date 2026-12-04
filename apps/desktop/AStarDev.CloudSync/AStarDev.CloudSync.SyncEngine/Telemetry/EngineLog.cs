using AStarDev.CloudSync.Errors;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.SyncEngine;

internal static partial class EngineLog
{
    [LoggerMessage(EventId = 1200, Level = LogLevel.Information, Message = "Planned job {Job}: {Queued} operations queued, {Conflicts} conflicts stored")]
    internal static partial void JobPlanned(ILogger logger, Guid job, int queued, int conflicts);

    [LoggerMessage(EventId = 1201, Level = LogLevel.Information, Message = "Crawl of job {Job} ended: {Summary}")]
    internal static partial void CrawlEnded(ILogger logger, Guid job, object? summary);

    [LoggerMessage(EventId = 1202, Level = LogLevel.Warning, Message = "Planning job {Job} after keep both failed: {Error} ({ErrorCode})")]
    internal static partial void PlanningAfterKeepBothFailed(ILogger logger, Guid job, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1203, Level = LogLevel.Error, Message = "The operation queue could not be read or written: {Error} ({ErrorCode})")]
    internal static partial void QueueUnavailable(ILogger logger, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1204, Level = LogLevel.Warning, Message = "Local observation of job {Job} ended: {Failure} ({ErrorCode})")]
    internal static partial void LocalObservationEnded(ILogger logger, Guid job, object? failure, ErrorCode errorCode);

    [LoggerMessage(EventId = 1205, Level = LogLevel.Warning, Message = "Delta processing of {Root} of job {Job} stopped; its token is kept: {Reason} ({ErrorCode})")]
    internal static partial void DeltaProcessingStopped(ILogger logger, string root, Guid job, object? reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 1206, Level = LogLevel.Warning, Message = "Listing {Root} failed, retrying in {Delay} (attempt {Attempt}): {Error} ({ErrorCode})")]
    internal static partial void ListingRetrying(ILogger logger, string root, TimeSpan delay, int attempt, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1207, Level = LogLevel.Error, Message = "Crawling {Root} of job {Job} stopped; its checkpoint is kept so the next run continues: {Reason} ({ErrorCode})")]
    internal static partial void CrawlStopped(ILogger logger, string root, Guid job, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 1208, Level = LogLevel.Warning, Message = "Local observation of job {Job} failed and will scan the whole root at the next change: {Failure} ({ErrorCode})")]
    internal static partial void LocalObservationFailed(ILogger logger, Guid job, object? failure, ErrorCode errorCode);

    [LoggerMessage(EventId = 1209, Level = LogLevel.Warning, Message = "Planning job {Job} after its crawl failed and will be retried next round: {Error} ({ErrorCode})")]
    internal static partial void PlanningAfterCrawlFailed(ILogger logger, Guid job, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1210, Level = LogLevel.Warning, Message = "The remotely deleted folder {RelativePath} of job {Job} could not be removed and will be retried next round: {Error} ({ErrorCode})")]
    internal static partial void FolderNotRemoved(ILogger logger, string relativePath, Guid job, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1211, Level = LogLevel.Warning, Message = "Removing remotely deleted folders of job {Job} failed and will be retried next round: {Error} ({ErrorCode})")]
    internal static partial void FolderCleanupFailed(ILogger logger, Guid job, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1212, Level = LogLevel.Warning, Message = "The downloaded file {RelativePath} of job {Job} could not be recorded and will be read by a later scan: {Failure} ({ErrorCode})")]
    internal static partial void DownloadNotRecorded(ILogger logger, string relativePath, Guid job, object? failure, ErrorCode errorCode);

    [LoggerMessage(EventId = 1213, Level = LogLevel.Warning, Message = "The folder {From} of job {Job} could not be moved to {To}; the job is held until it can be: {Error} ({ErrorCode})")]
    internal static partial void FolderNotMoved(ILogger logger, string from, string to, Guid job, object? error, ErrorCode errorCode);

    [LoggerMessage(EventId = 1214, Level = LogLevel.Warning, Message = "Moving renamed folders of job {Job} failed and will be retried next round: {Error} ({ErrorCode})")]
    internal static partial void FolderMovesFailed(ILogger logger, Guid job, object? error, ErrorCode errorCode);
}
