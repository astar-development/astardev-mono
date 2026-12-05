using System.Globalization;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.WallhavenScraper.Composition;

/// <summary>The scraper's service graph in one place, so the application and the tests compose the same services.</summary>
internal static class ScraperServiceCollectionExtensions
{
    /// <summary>The <c>service.name</c> the scraper's telemetry is reported under.</summary>
    public const string ServiceName = "astardev-wallhaven-scraper";

    /// <summary>Registers the database at <paramref name="databasePath"/>, the localised texts for the current UI culture and the settings editor.</summary>
    /// <example>
    /// <code>
    /// builder.Services.AddWallhavenScraper(ScraperDatabase.DefaultPath());
    /// </code>
    /// </example>
    public static IServiceCollection AddWallhavenScraper(this IServiceCollection services, string databasePath) =>
        services
            .AddSingleton(new ScraperDatabase(databasePath))
            .AddSingleton<IScraperStore, ScraperStore>()
            .AddSingleton(_ => LocalisationService.Load(typeof(ScraperServiceCollectionExtensions).Assembly, CultureInfo.CurrentUICulture.Name))
            .AddSingleton<SettingsViewModel>();
}
