using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Schedule;

/// <summary>The schedule's log messages: its units installed and removed, and the headless verbs' runs. No path is logged.</summary>
internal static partial class ScheduleLog
{
    [LoggerMessage(EventId = 140, Level = LogLevel.Information, Message = "The {Job} schedule was installed")]
    public static partial void Installed(ILogger logger, ScheduledJob job);

    [LoggerMessage(EventId = 141, Level = LogLevel.Information, Message = "The {Job} schedule was removed")]
    public static partial void Removed(ILogger logger, ScheduledJob job);

    [LoggerMessage(EventId = 142, Level = LogLevel.Warning, Message = "The {Job} schedule could not be changed: {Reason}")]
    public static partial void ChangeFailed(ILogger logger, ScheduledJob job, string reason);

    [LoggerMessage(EventId = 143, Level = LogLevel.Information, Message = "The {Job} run waits for the desktop session to share its display and D-Bus with systemd")]
    public static partial void SessionNotReady(ILogger logger, ScheduledJob job);

    [LoggerMessage(EventId = 144, Level = LogLevel.Information, Message = "The {Job} run finished: {Outcome}")]
    public static partial void Ran(ILogger logger, ScheduledJob job, string outcome);

    [LoggerMessage(EventId = 145, Level = LogLevel.Warning, Message = "The {Job} run failed: {Reason}")]
    public static partial void RunFailed(ILogger logger, ScheduledJob job, string reason);
}
