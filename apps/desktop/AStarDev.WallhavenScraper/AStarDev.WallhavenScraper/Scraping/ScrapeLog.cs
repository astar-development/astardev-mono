using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>The scrape's log messages. None takes the API key, and no reason passed in holds it: the key only ever travels in a request header.</summary>
internal static partial class ScrapeLog
{
    [LoggerMessage(EventId = 200, Level = LogLevel.Information, Message = "Search category {Category} skipped: complete and unchanged")]
    public static partial void CategorySkipped(ILogger logger, string category);

    [LoggerMessage(EventId = 209, Level = LogLevel.Information, Message = "Search category {Category} skipped: scraped within the last seven days")]
    public static partial void CategoryScrapedRecently(ILogger logger, string category);

    [LoggerMessage(EventId = 201, Level = LogLevel.Information, Message = "Search category {Category} page {Page} of {LastPage} done; {Downloaded} downloaded")]
    public static partial void PageDone(ILogger logger, string category, int page, int lastPage, int downloaded);

    [LoggerMessage(EventId = 202, Level = LogLevel.Warning, Message = "Search category {Category} stopped: {Reason}")]
    public static partial void CategoryFailed(ILogger logger, string category, string reason);

    [LoggerMessage(EventId = 203, Level = LogLevel.Warning, Message = "Wallpaper {WallpaperId} not ingested: {Reason}")]
    public static partial void WallpaperFailed(ILogger logger, string wallpaperId, string reason);

    [LoggerMessage(EventId = 204, Level = LogLevel.Information, Message = "Wallpaper {WallpaperId} ignored: it has a tag flagged ignore")]
    public static partial void WallpaperIgnored(ILogger logger, string wallpaperId);

    [LoggerMessage(EventId = 205, Level = LogLevel.Warning, Message = "Wallhaven rate limited the scraper; retry {Retry} in {Delay}")]
    public static partial void RateLimited(ILogger logger, TimeSpan delay, int retry);

    [LoggerMessage(EventId = 206, Level = LogLevel.Information, Message = "Scrape run finished: {Downloaded} downloaded, {FailedCategories} searches failed")]
    public static partial void Finished(ILogger logger, int downloaded, int failedCategories);

    [LoggerMessage(EventId = 207, Level = LogLevel.Information, Message = "Scrape run cancelled")]
    public static partial void Cancelled(ILogger logger);

    [LoggerMessage(EventId = 208, Level = LogLevel.Warning, Message = "Scrape run could not start: {Reason}")]
    public static partial void StartFailed(ILogger logger, string reason);

    [LoggerMessage(EventId = 220, Level = LogLevel.Information, Message = "{List} page {Page} of {LastPage} done; {Downloaded} downloaded")]
    public static partial void ListPageDone(ILogger logger, string list, int page, int lastPage, int downloaded);

    [LoggerMessage(EventId = 221, Level = LogLevel.Warning, Message = "{List} stopped: {Reason}")]
    public static partial void ListFailed(ILogger logger, string list, string reason);
}
