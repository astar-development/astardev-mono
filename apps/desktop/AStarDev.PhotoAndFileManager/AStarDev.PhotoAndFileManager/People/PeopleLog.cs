using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.People;

/// <summary>The people grouping's and people tags' log messages. Counts only: no name and no path.</summary>
internal static partial class PeopleLog
{
    [LoggerMessage(EventId = 180, Level = LogLevel.Information, Message = "Faces grouped into people: {Faces} faces considered")]
    public static partial void Grouped(ILogger logger, int faces);

    [LoggerMessage(EventId = 181, Level = LogLevel.Warning, Message = "Faces could not be grouped into people: {Reason}")]
    public static partial void GroupingFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 182, Level = LogLevel.Information, Message = "People tags stored for {Stored} photos")]
    public static partial void TagsStored(ILogger logger, int stored);

    [LoggerMessage(EventId = 184, Level = LogLevel.Warning, Message = "People tags could not be stored: {Reason}")]
    public static partial void TagsFailed(ILogger logger, string reason);
}
