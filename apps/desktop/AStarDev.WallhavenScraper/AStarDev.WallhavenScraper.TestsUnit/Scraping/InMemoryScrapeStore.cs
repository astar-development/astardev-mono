using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

/// <summary>The scrape store kept in memory, so a test can seed and inspect it.</summary>
internal sealed class InMemoryScrapeStore : IScrapeStore, IPendingTagStore
{
    public List<PendingTag> Pending { get; } = [];

    public HashSet<WallpaperId> Downloaded { get; } = [];

    public HashSet<WallpaperId> Ignored { get; } = [];

    public Dictionary<WallhavenTagId, TagFlag> TagFlags { get; } = [];

    public List<(WallhavenTagId Category, int ImageCount, int LastPage, int TotalPages)> SavedProgress { get; } = [];

    public List<(WallhavenTagId Category, DateOnly Day)> Scraped { get; } = [];

    public Task<Result<IReadOnlySet<WallpaperId>, ScraperError>> FindKnownAsync(IReadOnlyCollection<WallpaperId> wallpaperIds, CancellationToken cancellationToken)
        => Ok<IReadOnlySet<WallpaperId>>(wallpaperIds.Where(id => Downloaded.Contains(id) || Ignored.Contains(id)).ToHashSet());

    public Task<Result<IReadOnlyDictionary<WallhavenTagId, TagFlag>, ScraperError>> LoadTagFlagsAsync(IReadOnlyCollection<WallhavenTagId> tagIds, CancellationToken cancellationToken)
        => Ok<IReadOnlyDictionary<WallhavenTagId, TagFlag>>(TagFlags.Where(pair => tagIds.Contains(pair.Key)).ToDictionary());

    public Task<Result<IReadOnlyList<TagFlag>, ScraperError>> LoadAllTagFlagsAsync(CancellationToken cancellationToken)
        => Ok<IReadOnlyList<TagFlag>>([.. TagFlags.Values.OrderBy(flag => flag.Name, StringComparer.Ordinal)]);

    public Task<Result<Unit, ScraperError>> SaveTagFlagsAsync(IReadOnlyList<TagFlag> flags, CancellationToken cancellationToken)
    {
        foreach (var flag in flags) TagFlags[flag.TagId] = flag;

        return Ok(Unit.Instance);
    }

    public Task<Result<Unit, ScraperError>> RecordDownloadedAsync(WallpaperId wallpaperId, IReadOnlyList<PendingTag> tags, CancellationToken cancellationToken)
    {
        _ = Downloaded.Add(wallpaperId);
        Pending.AddRange(tags);

        return Ok(Unit.Instance);
    }

    public Task<Result<Unit, ScraperError>> RecordIgnoredAsync(WallpaperId wallpaperId, CancellationToken cancellationToken)
    {
        _ = Ignored.Add(wallpaperId);

        return Ok(Unit.Instance);
    }

    public Task<Result<Unit, ScraperError>> SaveProgressAsync(WallhavenTagId category, int imageCount, int lastPageVisited, int totalPages, CancellationToken cancellationToken)
    {
        SavedProgress.Add((category, imageCount, lastPageVisited, totalPages));

        return Ok(Unit.Instance);
    }

    public Task<Result<Unit, ScraperError>> SaveScrapedOnAsync(WallhavenTagId category, DateOnly day, CancellationToken cancellationToken)
    {
        Scraped.Add((category, day));

        return Ok(Unit.Instance);
    }

    public Task<Result<IReadOnlyList<PendingTag>, ScraperError>> LoadPendingTagsAsync(CancellationToken cancellationToken)
        => Ok<IReadOnlyList<PendingTag>>([.. Pending]);

    public Task<Result<Unit, ScraperError>> RemovePendingTagsAsync(IReadOnlyCollection<string> localPaths, CancellationToken cancellationToken)
    {
        _ = Pending.RemoveAll(tag => localPaths.Contains(tag.LocalPath));

        return Ok(Unit.Instance);
    }

    private static Task<Result<T, ScraperError>> Ok<T>(T value) => Task.FromResult<Result<T, ScraperError>>(new Ok<T, ScraperError>(value));
}
