using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Tags;

/// <summary>The AI tagger's log messages. Counts only: no path and no tag.</summary>
internal static partial class TagLog
{
    [LoggerMessage(EventId = 170, Level = LogLevel.Information, Message = "AI tags: {Scored} photos scored, tags stored for {Tagged} photos")]
    public static partial void Done(ILogger logger, int scored, int tagged);

    [LoggerMessage(EventId = 172, Level = LogLevel.Warning, Message = "AI tags could not be scored or stored: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
