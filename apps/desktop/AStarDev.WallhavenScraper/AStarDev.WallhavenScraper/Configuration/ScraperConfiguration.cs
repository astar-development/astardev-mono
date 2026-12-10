namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>The working scraper settings. Browser login, headless, slow-motion, image pause, subscriptions and sub-directory settings of the old app are gone on purpose.</summary>
/// <param name="BaseUrl">The Wallhaven site address, for example <c>https://wallhaven.cc/</c>.</param>
/// <param name="SearchStringPrefix">Put before a category's tag id to make its search path.</param>
/// <param name="SearchStringSuffix">Put after a category's tag id; ends with the page parameter.</param>
/// <param name="TopWallpapers">The Top list's API search path; ends with the page parameter.</param>
/// <param name="RootDirectory">The legacy <c>rootDirectory</c>.</param>
/// <param name="BaseSaveDirectory">The legacy <c>baseSaveDirectory</c>.</param>
/// <param name="BaseDirectory">The folder wallpapers are saved under.</param>
/// <param name="BaseDirectoryFamous">The folder wallpapers with a famous tag are saved under.</param>
/// <param name="ApiKey">The Wallhaven API key; never logged or shown.</param>
/// <param name="RunHot">Whether a run scrapes Hot. Off by default, so an existing setup keeps running Categories only.</param>
/// <param name="RunTop">Whether a run scrapes Top. Off by default.</param>
/// <param name="RunCategories">Whether a run scrapes Categories. On by default.</param>
public sealed record ScraperSettings(
    string BaseUrl,
    string SearchStringPrefix,
    string SearchStringSuffix,
    string TopWallpapers,
    string RootDirectory,
    string BaseSaveDirectory,
    string BaseDirectory,
    string BaseDirectoryFamous,
    ApiKey ApiKey,
    bool RunHot = false,
    bool RunTop = false,
    bool RunCategories = true);

/// <summary>A Wallhaven tag search with its resume progress.</summary>
/// <param name="TagId">The Wallhaven tag searched for.</param>
/// <param name="Name">The name shown for the category and used for its folder.</param>
/// <param name="LastKnownImageCount">Wallhaven's total for the search when it was last read.</param>
/// <param name="LastPageVisited">The last complete page.</param>
/// <param name="TotalPages">Wallhaven's page count for the search when it was last read.</param>
/// <param name="IncludeInSearch">Whether a Categories run searches it.</param>
/// <param name="LastScraped">The local day a Categories run last finished it; runs skip it for seven days. <see langword="null"/> when never finished.</param>
public sealed record SearchCategory(WallhavenTagId TagId, string Name, int LastKnownImageCount, int LastPageVisited, int TotalPages, bool IncludeInSearch, DateOnly? LastScraped = null);

/// <summary>Everything the settings editor edits, imports and exports.</summary>
/// <param name="Settings">The working settings.</param>
/// <param name="SearchCategories">The tag searches with their progress.</param>
/// <param name="PersonCategories">The Wallhaven tag categories whose upper-case tags name a person, so each gets a folder.</param>
/// <param name="FamousPeople">The people whose wallpapers go under the famous folder, matched against person tag names.</param>
public sealed record ScraperConfiguration(ScraperSettings Settings, IReadOnlyList<SearchCategory> SearchCategories, IReadOnlyList<string> PersonCategories, IReadOnlyList<string> FamousPeople)
{
    /// <summary>
    /// A new scraper's configuration: the Wallhaven address, the old scraper's Categories search (newest first, every purity, no AI art), a month's
    /// toplist of people for Top, no categories,
    /// no key, the default person categories and the default famous people.
    /// </summary>
    public static ScraperConfiguration Empty { get; } = new(
        new ScraperSettings(
            "https://wallhaven.cc/",
            "api/v1/search?q=id:",
            "&categories=001&purity=111&sorting=date_added&order=desc&ai_art_filter=0&page=",
            "api/v1/search?categories=001&purity=111&sorting=toplist&topRange=1M&ai_art_filter=0&page=",
            string.Empty,
            string.Empty,
            string.Empty,
            string.Empty,
            ApiKey.None),
        [],
        PersonCategoryDefaults.Names,
        FamousPeopleDefaults.Names);
}

/// <summary>The person categories a new scraper starts with: the old scraper's, plus Musicians so singers get a folder.</summary>
public static class PersonCategoryDefaults
{
    /// <summary>Celebrities, Models, Pornstars, Other Figures, Actress and Musicians.</summary>
    public static IReadOnlyList<string> Names { get; } = ["Celebrities", "Models", "Pornstars", "Other Figures", "Actress", "Musicians"];
}

/// <summary>Why reading, writing or storing the configuration failed.</summary>
/// <param name="Reason">A plain explanation; never holds the API key.</param>
public sealed record ScraperError(string Reason);

/// <summary>Whether an export writes the API key. Exports leave it out unless the user asks, so a shared file does not leak it.</summary>
public enum ApiKeyExport
{
    /// <summary>The key is left out.</summary>
    Exclude,

    /// <summary>The key is written.</summary>
    Include
}
