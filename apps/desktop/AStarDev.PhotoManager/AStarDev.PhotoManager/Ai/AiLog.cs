using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Ai;

/// <summary>The AI features' log messages: model names and counts, never a photo's path.</summary>
internal static partial class AiLog
{
    [LoggerMessage(EventId = 160, Level = LogLevel.Information, Message = "AI model downloaded and checked: {Model}")]
    public static partial void Downloaded(ILogger logger, string model);

    [LoggerMessage(EventId = 161, Level = LogLevel.Warning, Message = "AI model not downloaded: {Model}: {Reason}")]
    public static partial void DownloadFailed(ILogger logger, string model, string reason);
}
