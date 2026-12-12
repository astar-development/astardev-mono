using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Cleanup;

/// <summary>The clean-up's log messages. Counts only: no path.</summary>
internal static partial class CleanupLog
{
    [LoggerMessage(EventId = 190, Level = LogLevel.Debug, Message = "Photo quality batch committed: {Done} scored, {NotDone} skipped or failed")]
    public static partial void QualityBatchCommitted(ILogger logger, int done, int notDone);

    [LoggerMessage(EventId = 191, Level = LogLevel.Warning, Message = "Photo quality worker failed: {Reason}")]
    public static partial void QualityFailed(ILogger logger, string reason);
}
