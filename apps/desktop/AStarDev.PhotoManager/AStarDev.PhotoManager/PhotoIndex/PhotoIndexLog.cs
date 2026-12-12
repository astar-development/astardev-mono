using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.PhotoIndex;

/// <summary>The photo index's log messages. Counts only: no file path, so no personal folder names reach the logs.</summary>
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
    public static partial void SimilarRefreshed(ILogger logger, int @checked, int pairs);

    [LoggerMessage(EventId = 109, Level = LogLevel.Warning, Message = "Similar photos could not be refreshed: {Reason}")]
    public static partial void SimilarRefreshFailed(ILogger logger, string reason);
}
