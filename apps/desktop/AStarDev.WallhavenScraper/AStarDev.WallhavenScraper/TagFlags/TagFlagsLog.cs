using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.TagFlags;

/// <summary>The tag flag editor's log messages.</summary>
internal static partial class TagFlagsLog
{
    [LoggerMessage(EventId = 230, Level = LogLevel.Information, Message = "Tag flags saved: {Count} changed")]
    public static partial void Saved(ILogger logger, int count);

    [LoggerMessage(EventId = 231, Level = LogLevel.Warning, Message = "Tag flags {Operation} failed: {Reason}")]
    public static partial void Failed(ILogger logger, string operation, string reason);
}
