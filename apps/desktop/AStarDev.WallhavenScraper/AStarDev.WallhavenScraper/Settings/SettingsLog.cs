using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Settings;

/// <summary>The settings editor's log messages. None takes the API key; only whether one is set.</summary>
internal static partial class SettingsLog
{
    [LoggerMessage(EventId = 100, Level = LogLevel.Information, Message = "Settings loaded with {CategoryCount} search categories; API key set: {ApiKeySet}")]
    public static partial void Loaded(ILogger logger, int categoryCount, bool apiKeySet);

    [LoggerMessage(EventId = 101, Level = LogLevel.Information, Message = "Settings saved with {CategoryCount} search categories; API key set: {ApiKeySet}")]
    public static partial void Saved(ILogger logger, int categoryCount, bool apiKeySet);

    [LoggerMessage(EventId = 102, Level = LogLevel.Information, Message = "Configuration imported with {CategoryCount} search categories")]
    public static partial void Imported(ILogger logger, int categoryCount);

    [LoggerMessage(EventId = 103, Level = LogLevel.Information, Message = "Configuration exported; API key included: {ApiKeyIncluded}")]
    public static partial void Exported(ILogger logger, bool apiKeyIncluded);

    [LoggerMessage(EventId = 105, Level = LogLevel.Information, Message = "Search path {Setting} rewritten from {Original} to {Rewritten}: Wallhaven's web search sends HTML, not JSON")]
    public static partial void SearchPathRewritten(ILogger logger, string setting, string original, string rewritten);

    [LoggerMessage(EventId = 104, Level = LogLevel.Warning, Message = "Settings {Operation} failed: {Reason}")]
    public static partial void Failed(ILogger logger, string operation, string reason);
}
