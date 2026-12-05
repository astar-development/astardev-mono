using System.Text.Json;

namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>Writes the configuration in the old scraper's <c>scrapeConfiguration</c> shape, so <see cref="LegacyConfigurationImport"/> reads it back.</summary>
internal static class ConfigurationExport
{
    /// <summary>The configuration as indented JSON. The API key is left out unless <paramref name="apiKey"/> is <see cref="ApiKeyExport.Include"/>.</summary>
    public static string ToJson(ScraperConfiguration configuration, ApiKeyExport apiKey = ApiKeyExport.Exclude)
    {
        var settings = configuration.Settings;
        var document = new ConfigurationDocument
        {
            ScrapeConfiguration = new ScrapeConfigurationSection
            {
                SearchConfiguration = new SearchConfigurationSection
                {
                    BaseUrl = settings.BaseUrl,
                    SearchStringPrefix = settings.SearchStringPrefix,
                    SearchStringSuffix = settings.SearchStringSuffix,
                    TopWallpapers = settings.TopWallpapers,
                    ApiKey = apiKey == ApiKeyExport.Include && settings.ApiKey.IsSet ? settings.ApiKey.Value : null,
                    SearchCategories = [.. configuration.SearchCategories.Select(category => new SearchCategorySection
                    {
                        Id = JsonSerializer.SerializeToElement(category.TagId.Value),
                        Name = category.Name,
                        LastKnownImageCount = category.LastKnownImageCount,
                        LastPageVisited = category.LastPageVisited,
                        TotalPages = category.TotalPages,
                        IncludeInSearch = category.IncludeInSearch
                    })],
                    PersonCategories = [.. configuration.PersonCategories],
                    FamousPeople = [.. configuration.FamousPeople]
                },
                ScrapeDirectories = new ScrapeDirectoriesSection
                {
                    RootDirectory = settings.RootDirectory,
                    BaseSaveDirectory = settings.BaseSaveDirectory,
                    BaseDirectory = settings.BaseDirectory,
                    BaseDirectoryFamous = settings.BaseDirectoryFamous
                }
            }
        };

        return JsonSerializer.Serialize(document, ConfigurationDocument.JsonOptions);
    }
}
