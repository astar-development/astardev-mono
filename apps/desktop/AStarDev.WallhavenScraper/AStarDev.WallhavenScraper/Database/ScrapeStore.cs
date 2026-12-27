using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.WallhavenScraper.Database;

/// <summary>What a scrape reads and records: known wallpaper ids, tag flags and category progress. Never files, sizes or hashes.</summary>
internal interface IScrapeStore
{
    /// <summary>Those of <paramref name="wallpaperIds"/> that were downloaded or ignored before.</summary>
    /// <returns>The known ids; or a <see cref="ScraperError"/> when the database cannot be read.</returns>
    Task<Result<IReadOnlySet<WallpaperId>, ScraperError>> FindKnownAsync(IReadOnlyCollection<WallpaperId> wallpaperIds, CancellationToken cancellationToken);

    /// <summary>The stored flags of those of <paramref name="tagIds"/> that are stored.</summary>
    /// <returns>The flags by tag id; or a <see cref="ScraperError"/> when the database cannot be read.</returns>
    Task<Result<IReadOnlyDictionary<WallhavenTagId, TagFlag>, ScraperError>> LoadTagFlagsAsync(IReadOnlyCollection<WallhavenTagId> tagIds, CancellationToken cancellationToken);

    /// <summary>Every stored tag flag, by name, for the tag flag editor.</summary>
    /// <returns>The flags; or a <see cref="ScraperError"/> when the database cannot be read.</returns>
    Task<Result<IReadOnlyList<TagFlag>, ScraperError>> LoadAllTagFlagsAsync(CancellationToken cancellationToken);

    /// <summary>Adds the new tags and replaces the stored ones.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was saved.</returns>
    Task<Result<Unit, ScraperError>> SaveTagFlagsAsync(IReadOnlyList<TagFlag> flags, CancellationToken cancellationToken);

    /// <summary>Remembers a downloaded wallpaper, so it is never fetched again, and queues its <paramref name="tags"/> for the photo and file manager in the same save.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was saved.</returns>
    Task<Result<Unit, ScraperError>> RecordDownloadedAsync(WallpaperId wallpaperId, IReadOnlyList<PendingTag> tags, CancellationToken cancellationToken);

    /// <summary>Remembers a wallpaper skipped for an ignored tag, so it is never fetched again.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was saved.</returns>
    Task<Result<Unit, ScraperError>> RecordIgnoredAsync(WallpaperId wallpaperId, CancellationToken cancellationToken);

    /// <summary>Saves a search category's progress after a complete page.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was saved.</returns>
    Task<Result<Unit, ScraperError>> SaveProgressAsync(WallhavenTagId category, int imageCount, int lastPageVisited, int totalPages, CancellationToken cancellationToken);

    /// <summary>Records <paramref name="day"/> as the day a search category was last finished.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was saved.</returns>
    Task<Result<Unit, ScraperError>> SaveScrapedOnAsync(WallhavenTagId category, DateOnly day, CancellationToken cancellationToken);
}

/// <summary>The tags queued for the photo and file manager, one row per tag of a downloaded file.</summary>
internal interface IPendingTagStore
{
    /// <summary>Every queued tag.</summary>
    /// <returns>The queued tags; or a <see cref="ScraperError"/> when the database cannot be read.</returns>
    Task<Result<IReadOnlyList<PendingTag>, ScraperError>> LoadPendingTagsAsync(CancellationToken cancellationToken);

    /// <summary>Removes every queued tag of the files at <paramref name="localPaths"/>.</summary>
    /// <returns><see cref="Unit"/>; or a <see cref="ScraperError"/> when nothing was removed.</returns>
    Task<Result<Unit, ScraperError>> RemovePendingTagsAsync(IReadOnlyCollection<string> localPaths, CancellationToken cancellationToken);
}

/// <summary>Keeps the scrape's records in the scraper's SQLite database.</summary>
/// <param name="database">Opens the database.</param>
internal sealed class ScrapeStore(ScraperDatabase database) : IScrapeStore, IPendingTagStore
{
    /// <inheritdoc/>
    public Task<Result<IReadOnlySet<WallpaperId>, ScraperError>> FindKnownAsync(IReadOnlyCollection<WallpaperId> wallpaperIds, CancellationToken cancellationToken)
        => RunAsync<IReadOnlySet<WallpaperId>>(async (context, token) =>
        {
            var downloaded = await context.DownloadedWallpapers.Where(row => wallpaperIds.Contains(row.WallpaperId)).Select(row => row.WallpaperId).ToListAsync(token);
            var ignored = await context.IgnoredWallpapers.Where(row => wallpaperIds.Contains(row.WallpaperId)).Select(row => row.WallpaperId).ToListAsync(token);

            return downloaded.Concat(ignored).ToHashSet();
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyDictionary<WallhavenTagId, TagFlag>, ScraperError>> LoadTagFlagsAsync(IReadOnlyCollection<WallhavenTagId> tagIds, CancellationToken cancellationToken)
        => RunAsync<IReadOnlyDictionary<WallhavenTagId, TagFlag>>(async (context, token)
            => await context.TagFlags.AsNoTracking().Where(row => tagIds.Contains(row.TagId)).ToDictionaryAsync(row => row.TagId, token), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<TagFlag>, ScraperError>> LoadAllTagFlagsAsync(CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<TagFlag>>(async (context, token) => await context.TagFlags.AsNoTracking().OrderBy(row => row.Name).ToListAsync(token), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> SaveTagFlagsAsync(IReadOnlyList<TagFlag> flags, CancellationToken cancellationToken)
        => SaveAsync(async (context, token) =>
        {
            var ids = flags.Select(flag => flag.TagId).ToList();
            var stored = await context.TagFlags.Where(row => ids.Contains(row.TagId)).Select(row => row.TagId).ToListAsync(token);
            foreach (var flag in flags)
            {
                if (stored.Contains(flag.TagId)) _ = context.TagFlags.Update(flag);
                else _ = context.TagFlags.Add(flag);
            }
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> RecordDownloadedAsync(WallpaperId wallpaperId, IReadOnlyList<PendingTag> tags, CancellationToken cancellationToken)
        => SaveAsync((context, token) =>
        {
            _ = context.DownloadedWallpapers.Add(new DownloadedWallpaper(wallpaperId));
            context.PendingTags.AddRange(tags);

            return Task.CompletedTask;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> RecordIgnoredAsync(WallpaperId wallpaperId, CancellationToken cancellationToken)
        => SaveAsync((context, _) => Task.FromResult(context.IgnoredWallpapers.Add(new IgnoredWallpaper(wallpaperId))), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> SaveProgressAsync(WallhavenTagId category, int imageCount, int lastPageVisited, int totalPages, CancellationToken cancellationToken)
        => RunAsync(async (context, token) =>
        {
            _ = await context.SearchCategories.Where(row => row.TagId == category).ExecuteUpdateAsync(row => row
                .SetProperty(column => column.LastKnownImageCount, imageCount)
                .SetProperty(column => column.LastPageVisited, lastPageVisited)
                .SetProperty(column => column.TotalPages, totalPages), token);

            return Unit.Instance;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> SaveScrapedOnAsync(WallhavenTagId category, DateOnly day, CancellationToken cancellationToken)
        => RunAsync(async (context, token) =>
        {
            _ = await context.SearchCategories.Where(row => row.TagId == category).ExecuteUpdateAsync(row => row.SetProperty(column => column.LastScraped, day), token);

            return Unit.Instance;
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<PendingTag>, ScraperError>> LoadPendingTagsAsync(CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<PendingTag>>(async (context, token) => await context.PendingTags.AsNoTracking().ToListAsync(token), cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Unit, ScraperError>> RemovePendingTagsAsync(IReadOnlyCollection<string> localPaths, CancellationToken cancellationToken)
        => RunAsync(async (context, token) =>
        {
            _ = await context.PendingTags.Where(row => localPaths.Contains(row.LocalPath)).ExecuteDeleteAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    private Task<Result<Unit, ScraperError>> SaveAsync(Func<ScraperDbContext, CancellationToken, Task> change, CancellationToken cancellationToken)
        => RunAsync(async (context, token) =>
        {
            await change(context, token);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    private Task<Result<T, ScraperError>> RunAsync<T>(Func<ScraperDbContext, CancellationToken, Task<T>> work, CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            await using var context = database.CreateContext();

            return await work(context, token);
        }, cancellationToken).ToResultAsync(exception => new ScraperError(exception.Message));
}
