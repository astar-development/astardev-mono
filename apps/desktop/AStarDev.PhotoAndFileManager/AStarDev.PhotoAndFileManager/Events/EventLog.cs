using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Events;

/// <summary>The event finder's log messages. Counts only: no path, place or name.</summary>
internal static partial class EventLog
{
    [LoggerMessage(EventId = 200, Level = LogLevel.Information, Message = "Photos grouped into {Events} events: {Grouped} photos in events, {FallbackDated} left out with only a fallback date")]
    public static partial void Grouped(ILogger logger, int events, int grouped, int fallbackDated);

    [LoggerMessage(EventId = 201, Level = LogLevel.Warning, Message = "Photos could not be grouped into events: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
