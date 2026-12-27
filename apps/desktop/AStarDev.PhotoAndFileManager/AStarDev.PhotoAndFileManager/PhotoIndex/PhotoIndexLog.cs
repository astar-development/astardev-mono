using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>The photo index's log messages. They include no file paths, so personal folder names do not reach the logs.</summary>
internal static partial class PhotoIndexLog
{
    [LoggerMessage(EventId = 100, Level = LogLevel.Information, Message = "Photo index synced from CloudSync: {Indexed} photos indexed")]
    public static partial void Synced(ILogger logger, long indexed);

    [LoggerMessage(EventId = 101, Level = LogLevel.Debug, Message = "CloudSync daemon not available; the photo index will try again at the next interval")]
    public static partial void DaemonUnavailable(ILogger logger);

    [LoggerMessage(EventId = 102, Level = LogLevel.Warning, Message = "The photo index could not be synced: {Reason}")]
    public static partial void SyncFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 103, Level = LogLevel.Information, Message = "CloudSync asked for a full resync; the photo index lists every image file again")]
    public static partial void FullResyncRequired(ILogger logger);

    [LoggerMessage(EventId = 104, Level = LogLevel.Debug, Message = "Photo metadata batch committed: {Read} read, {NotRead} failed or skipped")]
    public static partial void MetadataBatchRead(ILogger logger, int read, int notRead);

    [LoggerMessage(EventId = 105, Level = LogLevel.Warning, Message = "Photo metadata could not be read: {Reason}")]
    public static partial void MetadataFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 106, Level = LogLevel.Debug, Message = "Perceptual hash batch committed: {Hashed} hashed, {NotHashed} failed or skipped")]
    public static partial void HashBatchCommitted(ILogger logger, int hashed, int notHashed);

    [LoggerMessage(EventId = 107, Level = LogLevel.Warning, Message = "Perceptual hashes could not be computed: {Reason}")]
    public static partial void HashFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 108, Level = LogLevel.Debug, Message = "Similar photos refreshed: {Checked} photos checked, {Pairs} pairs found")]
    public static partial void SimilarRefreshed(ILogger logger, int @checked, long pairs);

    [LoggerMessage(EventId = 109, Level = LogLevel.Warning, Message = "Similar photos could not be refreshed: {Reason}")]
    public static partial void SimilarRefreshFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 110, Level = LogLevel.Debug, Message = "Similar photo refresh phase started: {RefreshId}; attempt {Attempt}; phase {Phase}; photos {Photos}; hashed {Hashed}; stale {Stale}; pairs {Pairs}")]
    public static partial void SimilarRefreshPhaseStarted(ILogger logger, string refreshId, int attempt, string phase, int? photos, int? hashed, int? stale, int? pairs);

    [LoggerMessage(EventId = 111, Level = LogLevel.Information, Message = "Similar photo refresh phase completed: {RefreshId}; attempt {Attempt}; phase {Phase}; duration {DurationMilliseconds} ms; {Details}")]
    public static partial void SimilarRefreshPhaseCompleted(ILogger logger, string refreshId, int attempt, string phase, double durationMilliseconds, string details);

    [LoggerMessage(EventId = 112, Level = LogLevel.Debug, Message = "Similar photo refresh phase failed: {RefreshId}; attempt {Attempt}; phase {Phase}; duration {DurationMilliseconds} ms; exception {ExceptionType}; {Reason}")]
    public static partial void SimilarRefreshPhaseFailed(ILogger logger, string refreshId, int attempt, string phase, double durationMilliseconds, string exceptionType, string reason);

    [LoggerMessage(EventId = 113, Level = LogLevel.Debug, Message = "Similar photo refresh retrying after snapshot changed: {RefreshId}; attempt {Attempt}")]
    public static partial void SimilarRefreshSnapshotChanged(ILogger logger, string refreshId, int attempt);

    [LoggerMessage(EventId = 114, Level = LogLevel.Debug, Message = "Similar photo refresh retrying after SQLite busy snapshot: {RefreshId}; attempt {Attempt}; SQLite error {ErrorCode}; extended {ExtendedErrorCode}")]
    public static partial void SimilarRefreshBusySnapshot(ILogger logger, string refreshId, int attempt, int errorCode, int extendedErrorCode);
}
