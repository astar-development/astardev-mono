using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>Where a search's wallpapers go and how their tags are judged.</summary>
/// <param name="Settings">The site, API key and save roots.</param>
/// <param name="PersonCategories">The Wallhaven tag categories whose new upper-case tags are names.</param>
/// <param name="FamousPeople">The names whose new tags are famous.</param>
/// <param name="CategoryName">The search's name; its slug is the last folder segment.</param>
internal sealed record ScrapeTarget(ScraperSettings Settings, IReadOnlyList<string> PersonCategories, IReadOnlyList<string> FamousPeople, string CategoryName)
{
    /// <summary>The Wallhaven site address; the caller checks <see cref="ScraperSettings.BaseUrl"/> is an absolute URL first.</summary>
    public Uri Site => new(Settings.BaseUrl);
}

/// <summary>How a page went.</summary>
/// <param name="Complete">Every wallpaper was downloaded, ignored or known; a page with a failure is not complete, so its progress is not saved.</param>
/// <param name="Counts">What happened to the page's wallpapers.</param>
internal sealed record PageOutcome(bool Complete, ScrapeCounts Counts);

/// <summary>
/// Ingests one search page: skips wallpaper ids downloaded or ignored before (the disk is never checked), fetches the rest's tags, stores their flags,
/// remembers a wallpaper with an ignored tag as ignored, and downloads every other one to its save location, queueing its tags for the photo and file manager.
/// </summary>
/// <param name="client">Talks to Wallhaven.</param>
/// <param name="store">Known ids and tag flags.</param>
/// <param name="pacing">The pause before each download.</param>
/// <param name="logger">Records each skip and failure.</param>
internal sealed class WallpaperIngestion(WallhavenClient client, IScrapeStore store, ScrapePacing pacing, ILogger<WallpaperIngestion> logger)
{
    /// <summary>Ingests <paramref name="wallpapers"/> one at a time. A wallpaper that fails is logged and makes the page incomplete; the rest still run.</summary>
    /// <param name="target">Where the wallpapers go.</param>
    /// <param name="wallpapers">The page's wallpapers.</param>
    /// <param name="saved">Called with the full path of each wallpaper as soon as it is saved and recorded; not for skipped or ignored ones.</param>
    /// <param name="cancellationToken">Stops the page.</param>
    public async Task<PageOutcome> IngestPageAsync(ScrapeTarget target, IReadOnlyList<SearchWallpaper> wallpapers, Action<string> saved, CancellationToken cancellationToken)
    {
        var known = await store.FindKnownAsync([.. wallpapers.Select(wallpaper => new WallpaperId(wallpaper.Id))], cancellationToken);
        if (known is Fail<IReadOnlySet<WallpaperId>, ScraperError> failure)
        {
            ScrapeLog.WallpaperFailed(logger, "page", failure.Error.Reason);
            return new PageOutcome(false, new ScrapeCounts(Failed: wallpapers.Count));
        }

        var knownIds = ((Ok<IReadOnlySet<WallpaperId>, ScraperError>)known).Value;
        var skipped = wallpapers.Count(wallpaper => knownIds.Contains(new WallpaperId(wallpaper.Id)));
        var outcome = new PageOutcome(true, new ScrapeCounts(Skipped: skipped));
        foreach (var wallpaper in wallpapers.Where(wallpaper => !knownIds.Contains(new WallpaperId(wallpaper.Id))))
        {
            var ingested = await IngestAsync(target, wallpaper, saved, cancellationToken);
            outcome = ingested.Match(
                downloaded => outcome with { Counts = outcome.Counts + (downloaded ? new ScrapeCounts(Downloaded: 1) : new ScrapeCounts(Ignored: 1)) },
                error =>
                {
                    ScrapeLog.WallpaperFailed(logger, wallpaper.Id, error.Reason);
                    return outcome with { Complete = false, Counts = outcome.Counts + new ScrapeCounts(Failed: 1) };
                });
        }

        return outcome;
    }

    /// <returns>Whether the wallpaper was downloaded (false when ignored); or the failure.</returns>
    private async Task<Result<bool, ScraperError>> IngestAsync(ScrapeTarget target, SearchWallpaper wallpaper, Action<string> saved, CancellationToken cancellationToken)
    {
        var id = new WallpaperId(wallpaper.Id);

        return await (await client.GetTagsAsync(target.Site, id, target.Settings.ApiKey, cancellationToken))
            .BindAsync(tags => ResolveFlagsAsync(target, tags, cancellationToken))
            .BindAsync(flags => flags.Any(flag => flag.Ignore) ? IgnoreAsync(id, cancellationToken) : DownloadAsync(target, wallpaper, flags, saved, cancellationToken));
    }

    private async Task<Result<IReadOnlyList<TagFlag>, ScraperError>> ResolveFlagsAsync(ScrapeTarget target, IReadOnlyList<WallhavenTag> tags, CancellationToken cancellationToken)
    {
        var flags = (await store.LoadTagFlagsAsync([.. tags.Select(tag => new WallhavenTagId(tag.Id))], cancellationToken))
            .Map(stored => TagFlagRules.Resolve(tags, stored, target.PersonCategories, target.FamousPeople));

        return await flags.BindAsync(SaveAsync);

        async Task<Result<IReadOnlyList<TagFlag>, ScraperError>> SaveAsync(IReadOnlyList<TagFlag> resolved)
            => (await store.SaveTagFlagsAsync(resolved, cancellationToken)).Map(_ => resolved);
    }

    private async Task<Result<bool, ScraperError>> IgnoreAsync(WallpaperId id, CancellationToken cancellationToken)
    {
        ScrapeLog.WallpaperIgnored(logger, id.Value);

        return (await store.RecordIgnoredAsync(id, cancellationToken)).Map(_ => false);
    }

    private async Task<Result<bool, ScraperError>> DownloadAsync(ScrapeTarget target, SearchWallpaper wallpaper, IReadOnlyList<TagFlag> flags, Action<string> saved, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(wallpaper.Path, UriKind.Absolute, out var imageUrl)) return new Fail<bool, ScraperError>(new ScraperError($"Wallhaven sent no usable image address for {wallpaper.Id}."));

        var id = new WallpaperId(wallpaper.Id);
        return await SaveLocation.For(target.Settings, target.CategoryName, id, SaveLocation.Extension(wallpaper), flags).BindAsync(DownloadToAsync);

        async Task<Result<bool, ScraperError>> DownloadToAsync(string path)
        {
            await pacing.WaitAsync(cancellationToken);

            return await (await client.DownloadAsync(imageUrl, path, cancellationToken)).BindAsync(_ => RecordAsync(Path.GetFullPath(path)));
        }

        async Task<Result<bool, ScraperError>> RecordAsync(string path)
            => (await store.RecordDownloadedAsync(id, [.. flags.Where(flag => !flag.Ignore).Select(flag => new PendingTag(path, flag.Name, flag.Category))], cancellationToken)).Map(_ =>
            {
                saved(path);

                return true;
            });
    }
}
