using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Places;

/// <summary>The place tagging's log messages. Counts only: no file path or place, so nothing personal reaches the logs.</summary>
internal static partial class PlaceTagLog
{
    [LoggerMessage(EventId = 150, Level = LogLevel.Information, Message = "Place tags sent to CloudSync: {Done} photos done, {NotYetKnown} not yet known to CloudSync")]
    public static partial void Sent(ILogger logger, int done, int notYetKnown);

    [LoggerMessage(EventId = 151, Level = LogLevel.Debug, Message = "CloudSync daemon not available; place tags will be sent at the next interval")]
    public static partial void DaemonUnavailable(ILogger logger);

    [LoggerMessage(EventId = 152, Level = LogLevel.Warning, Message = "Place tags could not be sent: {Reason}")]
    public static partial void Failed(ILogger logger, string reason);
}
