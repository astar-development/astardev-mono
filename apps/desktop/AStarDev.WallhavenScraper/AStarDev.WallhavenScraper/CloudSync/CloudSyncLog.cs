using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.CloudSync;

/// <summary>The log messages of the links to CloudSync and the photo and file manager. Counts only: no file path, so no personal folder names reach the logs.</summary>
internal static partial class CloudSyncLog
{
    [LoggerMessage(EventId = 400, Level = LogLevel.Information, Message = "Tags sent to the photo and file manager: {Tagged} files tagged, {Waiting} not known yet, {Outside} outside every synced folder")]
    public static partial void BatchSent(ILogger logger, int tagged, int waiting, int outside);

    [LoggerMessage(EventId = 401, Level = LogLevel.Debug, Message = "Photo and file manager not running; {Files} files keep their queued tags")]
    public static partial void PhotoManagerUnavailable(ILogger logger, int files);

    [LoggerMessage(EventId = 402, Level = LogLevel.Warning, Message = "The photo and file manager did not take a batch of {Files} files; they stay queued")]
    public static partial void BatchRefused(ILogger logger, int files);

    [LoggerMessage(EventId = 403, Level = LogLevel.Information, Message = "Queued tags of {Files} files dropped: the files no longer exist")]
    public static partial void GoneDropped(ILogger logger, int files);

    [LoggerMessage(EventId = 404, Level = LogLevel.Warning, Message = "The queued tags could not be read or updated: {Reason}")]
    public static partial void QueueFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 405, Level = LogLevel.Warning, Message = "{Count} save folders are outside every CloudSync sync scope")]
    public static partial void SaveRootsOutside(ILogger logger, int count);

    [LoggerMessage(EventId = 406, Level = LogLevel.Information, Message = "The save folders could not be checked against CloudSync: {Reason}")]
    public static partial void SaveRootsUnchecked(ILogger logger, string reason);
}
