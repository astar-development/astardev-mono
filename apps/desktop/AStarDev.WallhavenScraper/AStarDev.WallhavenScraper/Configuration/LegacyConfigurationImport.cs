using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>Reads the old scraper's <c>scrapeConfiguration</c> JSON, and this app's exports, which share its shape.</summary>
internal static class LegacyConfigurationImport
{
    /// <summary>
    /// Takes the working settings, directories and search categories with their progress. The login email, username and password,
    /// and the dead settings, are never read. A file without a key gives <see cref="ApiKey.None"/>, and one without person categories gives none,
    /// so the caller can keep what it already has.
    /// </summary>
    /// <returns>The configuration; or a <see cref="ScraperError"/> when the text is not JSON or has no <c>scrapeConfiguration.searchConfiguration</c>.</returns>
    public static Result<ScraperConfiguration, ScraperError> Parse(string json)
        => Try.Run(() => JsonSerializer.Deserialize<ConfigurationDocument>(json, ConfigurationDocument.JsonOptions))
            .ToResult(exception => new ScraperError(exception.Message))
            .Bind(ToConfiguration);

    private static Result<ScraperConfiguration, ScraperError> ToConfiguration(ConfigurationDocument? document)
    {
        if (document?.ScrapeConfiguration?.SearchConfiguration is not { } search)
            return new ScraperError("The file has no scrapeConfiguration.searchConfiguration section.");

        var directories = document.ScrapeConfiguration.ScrapeDirectories ?? new ScrapeDirectoriesSection();
        var settings = new ScraperSettings(
            search.BaseUrl ?? string.Empty,
            search.SearchStringPrefix ?? string.Empty,
            search.SearchStringSuffix ?? string.Empty,
            search.TopWallpapers ?? string.Empty,
            directories.RootDirectory ?? string.Empty,
            directories.BaseSaveDirectory ?? string.Empty,
            directories.BaseDirectory ?? string.Empty,
            directories.BaseDirectoryFamous ?? string.Empty,
            new ApiKey(search.ApiKey ?? string.Empty));
        var categories = (search.SearchCategories ?? [])
            .Select(category => new SearchCategory(new WallhavenTagId(category.Id), category.Name ?? string.Empty, category.LastKnownImageCount, category.LastPageVisited, category.TotalPages, category.IncludeInSearch))
            .ToList();

        return new ScraperConfiguration(settings, categories, search.PersonCategories ?? []);
    }
}
