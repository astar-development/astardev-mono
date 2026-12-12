using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Ai;

/// <summary>The AI features' log messages: model names and counts, never a photo's path.</summary>
internal static partial class AiLog
{
    [LoggerMessage(EventId = 160, Level = LogLevel.Information, Message = "AI model downloaded and checked: {Model}")]
    public static partial void Downloaded(ILogger logger, string model);

    [LoggerMessage(EventId = 161, Level = LogLevel.Warning, Message = "AI model not downloaded: {Model}: {Reason}")]
    public static partial void DownloadFailed(ILogger logger, string model, string reason);

    [LoggerMessage(EventId = 162, Level = LogLevel.Debug, Message = "CLIP embedding batch committed: {Embedded} embedded, {NotEmbedded} failed or skipped")]
    public static partial void ClipBatchCommitted(ILogger logger, int embedded, int notEmbedded);

    [LoggerMessage(EventId = 163, Level = LogLevel.Warning, Message = "CLIP embeddings could not be computed: {Reason}")]
    public static partial void ClipFailed(ILogger logger, string reason);
}
