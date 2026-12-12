using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.People;

/// <summary>The people grouping's log messages. Counts only: no name and no path.</summary>
internal static partial class PeopleLog
{
    [LoggerMessage(EventId = 180, Level = LogLevel.Information, Message = "Faces grouped into people: {Faces} faces considered")]
    public static partial void Grouped(ILogger logger, int faces);

    [LoggerMessage(EventId = 181, Level = LogLevel.Warning, Message = "Faces could not be grouped into people: {Reason}")]
    public static partial void GroupingFailed(ILogger logger, string reason);
}
