using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.People;

/// <summary>The people grouping's and people tags' log messages. Counts only: no name and no path.</summary>
internal static partial class PeopleLog
{
    [LoggerMessage(EventId = 180, Level = LogLevel.Information, Message = "Faces grouped into people: {Faces} faces considered")]
    public static partial void Grouped(ILogger logger, int faces);

    [LoggerMessage(EventId = 181, Level = LogLevel.Warning, Message = "Faces could not be grouped into people: {Reason}")]
    public static partial void GroupingFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 182, Level = LogLevel.Information, Message = "People tags: sent for {Sent} photos, {NotYetKnown} not yet known to CloudSync")]
    public static partial void TagsSent(ILogger logger, int sent, int notYetKnown);

    [LoggerMessage(EventId = 183, Level = LogLevel.Debug, Message = "CloudSync daemon not available; people tags will be sent at the next interval")]
    public static partial void TagsDaemonUnavailable(ILogger logger);

    [LoggerMessage(EventId = 184, Level = LogLevel.Warning, Message = "People tags could not be sent: {Reason}")]
    public static partial void TagsFailed(ILogger logger, string reason);
}
