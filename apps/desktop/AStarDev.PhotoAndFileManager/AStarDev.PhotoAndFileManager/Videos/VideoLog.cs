using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Videos;

/// <summary>The video worker's log messages. Counts only: no path.</summary>
internal static partial class VideoLog
{
    [LoggerMessage(EventId = 195, Level = LogLevel.Debug, Message = "Video batch committed: {Done} read, {NotDone} failed")]
    public static partial void BatchCommitted(ILogger logger, int done, int notDone);

    [LoggerMessage(EventId = 196, Level = LogLevel.Warning, Message = "Videos could not be read: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
