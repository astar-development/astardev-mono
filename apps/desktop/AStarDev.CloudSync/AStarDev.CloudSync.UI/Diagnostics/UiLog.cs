using AStarDev.CloudSync.Errors;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.UI.Diagnostics;

internal static partial class UiLog
{
    [LoggerMessage(EventId = 7000, Level = LogLevel.Error, Message = "Theme {Theme} could not be applied: {Reason} ({ErrorCode})")]
    internal static partial void ThemeFailed(ILogger logger, string theme, string reason, ErrorCode errorCode);

    [LoggerMessage(EventId = 7001, Level = LogLevel.Information, Message = "Start at login changed, now on: {On}")]
    internal static partial void LoginStartupChanged(ILogger logger, bool on);

    [LoggerMessage(EventId = 7002, Level = LogLevel.Warning, Message = "Start at login could not change, asked on: {On}: {Reason}")]
    internal static partial void LoginStartupFailed(ILogger logger, bool on, string reason);
}
