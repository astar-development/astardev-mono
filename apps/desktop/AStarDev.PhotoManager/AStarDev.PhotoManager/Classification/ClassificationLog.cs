using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Classification;

/// <summary>Classification's log messages. They hold no path, name or term, so nothing personal reaches the logs.</summary>
internal static partial class ClassificationLog
{
    [LoggerMessage(EventId = 230, Level = LogLevel.Information, Message = "The classification seed was applied")]
    public static partial void SeedApplied(ILogger logger);

    [LoggerMessage(EventId = 231, Level = LogLevel.Warning, Message = "The classification seed was not applied: {Reason}")]
    public static partial void SeedFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 232, Level = LogLevel.Warning, Message = "New and renamed files were not classified and will be tried again: {Reason}")]
    public static partial void FilesNotClassified(ILogger logger, ClassificationFailure reason);

    [LoggerMessage(EventId = 233, Level = LogLevel.Information, Message = "The reclassify went through {Files} files")]
    public static partial void Reclassified(ILogger logger, long files);

    [LoggerMessage(EventId = 234, Level = LogLevel.Warning, Message = "The reclassify stopped early: {Reason}")]
    public static partial void ReclassifyFailed(ILogger logger, ClassificationFailure reason);
}
