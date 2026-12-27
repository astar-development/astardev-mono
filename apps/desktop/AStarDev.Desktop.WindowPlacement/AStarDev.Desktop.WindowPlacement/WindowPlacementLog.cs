using Microsoft.Extensions.Logging;

namespace AStarDev.Desktop.WindowPlacement;

internal static partial class WindowPlacementLog
{
    [LoggerMessage(EventId = 12000, Level = LogLevel.Warning, Message = "The window placement in {Path} could not be read; the window opens at its default size")]
    internal static partial void ReadFailed(ILogger logger, string path, Exception exception);

    [LoggerMessage(EventId = 12001, Level = LogLevel.Warning, Message = "The window placement could not be saved to {Path}")]
    internal static partial void WriteFailed(ILogger logger, string path, Exception exception);
}
