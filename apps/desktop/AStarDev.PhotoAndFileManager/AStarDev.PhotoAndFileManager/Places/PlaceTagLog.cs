using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Places;

/// <summary>The place tagging's log messages. Counts only: no file path or place, so nothing personal reaches the logs.</summary>
internal static partial class PlaceTagLog
{
    [LoggerMessage(EventId = 150, Level = LogLevel.Information, Message = "Place tags stored for {Done} photos")]
    public static partial void Stored(ILogger logger, int done);

    [LoggerMessage(EventId = 152, Level = LogLevel.Warning, Message = "Place tags could not be stored: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
