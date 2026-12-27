using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Memories;

/// <summary>The memories notification's log messages. No photo is named, so its folder names do not reach the logs.</summary>
internal static partial class MemoriesNotifierLog
{
    [LoggerMessage(EventId = 130, Level = LogLevel.Information, Message = "Memories notification shown for {Count} photos on this day; clicked: {Clicked}")]
    public static partial void Shown(ILogger logger, int count, bool clicked);

    [LoggerMessage(EventId = 131, Level = LogLevel.Warning, Message = "The memories notification could not be shown: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
