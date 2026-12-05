using System.Text.Json;
using System.Text.Json.Serialization;

namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>
/// The JSON shape of the old scraper's <c>scrapeConfiguration</c> file, used to import it and to export. It has no property for the
/// <c>userConfiguration</c> credentials or the dead settings, so those are never read into memory.
/// </summary>
internal sealed class ConfigurationDocument
{
    public static JsonSerializerOptions JsonOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        WriteIndented = true
    };

    public ScrapeConfigurationSection? ScrapeConfiguration { get; init; }
}

internal sealed class ScrapeConfigurationSection
{
    public SearchConfigurationSection? SearchConfiguration { get; init; }

    public ScrapeDirectoriesSection? ScrapeDirectories { get; init; }
}

internal sealed class SearchConfigurationSection
{
    public string? BaseUrl { get; init; }

    public string? SearchStringPrefix { get; init; }

    public string? SearchStringSuffix { get; init; }

    public string? TopWallpapers { get; init; }

    /// <summary>Only in files this app exports with the key; the old app's files have none.</summary>
    public string? ApiKey { get; init; }

    public List<SearchCategorySection>? SearchCategories { get; init; }

    /// <summary>Only in files this app exports.</summary>
    public List<string>? PersonCategories { get; init; }

    /// <summary>Only in files this app exports.</summary>
    public List<string>? FamousPeople { get; init; }
}

internal sealed class SearchCategorySection
{
    public JsonElement? Id { get; init; }

    public string? Name { get; init; }

    public int LastKnownImageCount { get; init; }

    public int LastPageVisited { get; init; }

    public int TotalPages { get; init; }

    public bool IncludeInSearch { get; init; } = true;
}

internal sealed class ScrapeDirectoriesSection
{
    public string? RootDirectory { get; init; }

    public string? BaseSaveDirectory { get; init; }

    public string? BaseDirectory { get; init; }

    public string? BaseDirectoryFamous { get; init; }
}
