using AStarDev.PhotoManager.Contracts;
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

    [LoggerMessage(EventId = 235, Level = LogLevel.Information, Message = "A tag request was answered: {Done} files {Outcome}, {NotYetKnown} not yet known, {Outside} outside every synced folder")]
    public static partial void TagRequestDone(ILogger logger, TaggingOutcome outcome, int done, int notYetKnown, int outside);

    [LoggerMessage(EventId = 236, Level = LogLevel.Warning, Message = "A tag request was refused and can be sent again: {Reason}")]
    public static partial void TagRequestFailed(ILogger logger, ClassificationFailure reason);

    [LoggerMessage(EventId = 237, Level = LogLevel.Warning, Message = "Other programs cannot send tags, because the photo manager cannot listen: {Reason}")]
    public static partial void TagRequestsNotServed(ILogger logger, string? reason);

    [LoggerMessage(EventId = 238, Level = LogLevel.Warning, Message = "The connection for tag requests failed: {Reason}")]
    public static partial void TagRequestConnectionFailed(ILogger logger, string? reason);
}
