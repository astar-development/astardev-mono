using System.Globalization;
using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>Reads the old scraper's <c>scrapeConfiguration</c> JSON, and this app's exports, which share its shape.</summary>
internal static class LegacyConfigurationImport
{
    /// <summary>
    /// Takes the working settings, directories and search categories with their progress. The login email, username and password,
    /// and the dead settings, are never read. Categories with tag ids that cannot be represented as a <see cref="long"/> are skipped and counted.
    /// A file without a key gives <see cref="ApiKey.None"/>, and one without person categories gives none, so the caller can keep what it already has.
    /// </summary>
    /// <returns>The configuration and skipped-category count; or a <see cref="ScraperError"/> when the text is not JSON or has no <c>scrapeConfiguration.searchConfiguration</c>.</returns>
    public static Result<LegacyConfigurationImportResult, ScraperError> Parse(string json)
        => Try.Run(() => JsonSerializer.Deserialize<ConfigurationDocument>(json, ConfigurationDocument.JsonOptions))
            .ToResult(exception => new ScraperError(exception.Message))
            .Bind(ToConfiguration);

    private static Result<LegacyConfigurationImportResult, ScraperError> ToConfiguration(ConfigurationDocument? document)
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
        var categories = new List<SearchCategory>();
        var skippedCategoryCount = 0;
        foreach (var category in search.SearchCategories ?? [])
        {
            if (!TryReadTagId(category.Id, out var tagId))
            {
                skippedCategoryCount++;
                continue;
            }

            categories.Add(new SearchCategory(new WallhavenTagId(tagId), category.Name ?? string.Empty, category.LastKnownImageCount, category.LastPageVisited, category.TotalPages, category.IncludeInSearch));
        }

        return new LegacyConfigurationImportResult(new ScraperConfiguration(settings, categories, search.PersonCategories ?? [], search.FamousPeople ?? []), skippedCategoryCount);
    }

    private static bool TryReadTagId(JsonElement? id, out long tagId)
    {
        tagId = default;
        if (id is not { } value) return false;

        return value.ValueKind switch
        {
            JsonValueKind.Number => value.TryGetInt64(out tagId),
            JsonValueKind.String => long.TryParse(value.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out tagId),
            _ => false
        };
    }
}

/// <summary>The imported configuration and the number of categories skipped because their tag ids were invalid.</summary>
internal sealed record LegacyConfigurationImportResult(ScraperConfiguration Configuration, int SkippedCategoryCount);
