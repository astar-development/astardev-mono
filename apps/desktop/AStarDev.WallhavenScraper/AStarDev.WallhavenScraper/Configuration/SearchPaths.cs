namespace AStarDev.WallhavenScraper.Configuration;

/// <summary>Keeps search paths on Wallhaven's JSON API: its web search, <c>search?</c>, sends an HTML page the scraper cannot read.</summary>
internal static class SearchPaths
{
    private const string WebSearch = "search?";

    private const string ApiSearch = "api/v1/search?";

    /// <summary>Rewrites a web search path, with or without a leading <c>/</c>, to the API search; returns any other path unchanged.</summary>
    public static string ToApi(string path)
    {
        var start = path.StartsWith('/') ? 1 : 0;

        return path.AsSpan(start).StartsWith(WebSearch, StringComparison.Ordinal) ? $"{path[..start]}{ApiSearch}{path[(start + WebSearch.Length)..]}" : path;
    }
}
