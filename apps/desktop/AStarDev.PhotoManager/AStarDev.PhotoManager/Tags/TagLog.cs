using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Tags;

/// <summary>The AI tagger's log messages. Counts only: no path and no tag.</summary>
internal static partial class TagLog
{
    [LoggerMessage(EventId = 170, Level = LogLevel.Information, Message = "AI tags: {Scored} photos scored, tags sent for {Tagged} photos, {NotYetKnown} not yet known to CloudSync")]
    public static partial void Done(ILogger logger, int scored, int tagged, int notYetKnown);

    [LoggerMessage(EventId = 171, Level = LogLevel.Debug, Message = "CloudSync daemon not available; AI tags will be sent at the next interval")]
    public static partial void DaemonUnavailable(ILogger logger);

    [LoggerMessage(EventId = 172, Level = LogLevel.Warning, Message = "AI tags could not be scored or sent: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
