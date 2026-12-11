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
}
