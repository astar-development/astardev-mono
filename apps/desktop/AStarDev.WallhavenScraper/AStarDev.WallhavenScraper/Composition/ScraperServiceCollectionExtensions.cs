using System.Globalization;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using AStarDev.WallhavenScraper.TagFlags;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.WallhavenScraper.Composition;

/// <summary>The scraper's service graph in one place, so the application and the tests compose the same services.</summary>
internal static class ScraperServiceCollectionExtensions
{
    /// <summary>The <c>service.name</c> the scraper's telemetry is reported under.</summary>
    public const string ServiceName = "astardev-wallhaven-scraper";

    /// <summary>
    /// Registers the database at <paramref name="databasePath"/>, the localised texts for the current UI culture, the settings editor, the tag flag editor, and the
    /// Hot, Top and Categories scrapes with their Wallhaven client: API key on <c>/api/</c> requests only, at most 40 API requests a minute, 429 retries and 2-3 s pacing.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddWallhavenScraper(ScraperDatabase.DefaultPath());
    /// </code>
    /// </example>
    public static IServiceCollection AddWallhavenScraper(this IServiceCollection services, string databasePath) =>
        services
            .AddSingleton(new ScraperDatabase(databasePath))
            .AddSingleton<IScraperStore, ScraperStore>()
            .AddSingleton<IScrapeStore, ScrapeStore>()
            .AddSingleton(_ => LocalisationService.Load(typeof(ScraperServiceCollectionExtensions).Assembly, CultureInfo.CurrentUICulture.Name))
            .AddSingleton<SettingsViewModel>()
            .AddSingleton<TagFlagEditorViewModel>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(WallhavenRateLimitingHandler.CreateLimiter())
            .AddSingleton(ScrapePacing.Default)
            .AddTransient<WallhavenApiKeyHandler>()
            .AddTransient<WallhavenRateLimitingHandler>()
            // shortcut: the singleton scrape keeps one typed client for the app's life, so its handlers never rotate; fine for a desktop app.
            .AddSingleton<WallpaperIngestion>()
            .AddSingleton<CategoryScrape>()
            .AddSingleton<HotAndTopScrape>()
            .AddSingleton<SearchOrchestrator>()
            .AddSingleton<ScrapeViewModel>()
            .AddHttpClient<WallhavenClient>(client => client.Timeout = WallhavenClient.Timeout)
            .AddHttpMessageHandler<WallhavenApiKeyHandler>()
            .AddHttpMessageHandler<WallhavenRateLimitingHandler>()
            .Services;
}
