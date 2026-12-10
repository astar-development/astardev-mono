using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>Where a run is.</summary>
/// <param name="Category">The search category's name, or Hot Wallpapers or Top Wallpapers.</param>
/// <param name="Page">The last page done, the page in progress when <paramref name="SavedFile"/> is set, or the stored last page when the category was skipped.</param>
/// <param name="LastPage">The category's page count.</param>
/// <param name="Downloaded">Wallpapers downloaded so far this run.</param>
/// <param name="SavedFile">The full path of the wallpaper just saved, on the report made for each download; <see langword="null"/> on the report made for each page.</param>
internal sealed record ScrapeProgress(string Category, int Page, int LastPage, int Downloaded, string? SavedFile = null);

/// <summary>How a run, or one of its modes, ended.</summary>
/// <param name="Downloaded">Wallpapers downloaded.</param>
/// <param name="FailedCategories">Searches (Hot, Top or a category) that stopped on an error; a category's progress stays at its last complete page.</param>
internal sealed record ScrapeSummary(int Downloaded, int FailedCategories);

/// <summary>
/// Runs Categories mode: each included search category is a Wallhaven search for its tag id. A category resumes at the page after its last complete page,
/// restarts at page 1 when Wallhaven's total or page count changed, and is skipped when complete and unchanged. Progress is saved after each complete page,
/// so a cancel or a failure keeps the pages done. A category that reaches its last page, or is found complete and unchanged, is stamped with today's local date,
/// and later runs skip it without a search for the next seven days.
/// </summary>
/// <param name="client">Reads search pages.</param>
/// <param name="ingestion">Ingests each page.</param>
/// <param name="store">Saves progress.</param>
/// <param name="pacing">The pause between pages.</param>
/// <param name="time">Gives today's local date.</param>
/// <param name="logger">Records skips, pages and failures.</param>
internal sealed class CategoryScrape(WallhavenClient client, WallpaperIngestion ingestion, IScrapeStore store, ScrapePacing pacing, TimeProvider time, ILogger<CategoryScrape> logger)
{
    /// <summary>Scrapes every included category, by name. A category that fails is logged and the next one runs; a cancellation is thrown.</summary>
    public async Task<ScrapeSummary> RunAsync(ScraperConfiguration configuration, Action<ScrapeProgress> report, CancellationToken cancellationToken)
    {
        if (!Uri.TryCreate(configuration.Settings.BaseUrl, UriKind.Absolute, out _))
        {
            ScrapeLog.CategoryFailed(logger, "all", "The site address is not an absolute URL.");
            return new ScrapeSummary(0, configuration.SearchCategories.Count(category => category.IncludeInSearch));
        }

        var summary = new ScrapeSummary(0, 0);
        foreach (var category in configuration.SearchCategories.Where(category => category.IncludeInSearch).OrderBy(category => category.Name, StringComparer.OrdinalIgnoreCase))
        {
            var target = new ScrapeTarget(configuration.Settings, configuration.PersonCategories, configuration.FamousPeople, category.Name);
            var result = await ScrapeAsync(target, category, downloaded => report(downloaded with { Downloaded = summary.Downloaded + downloaded.Downloaded }), cancellationToken);
            summary = result.Match(
                downloaded => summary with { Downloaded = summary.Downloaded + downloaded },
                error =>
                {
                    ScrapeLog.CategoryFailed(logger, category.Name, error.Reason);
                    return summary with { Downloaded = summary.Downloaded + error.Downloaded, FailedCategories = summary.FailedCategories + 1 };
                });
        }

        return summary;
    }

    /// <returns>The wallpapers downloaded; or the failure with the wallpapers downloaded before it.</returns>
    private async Task<Result<int, CategoryFailure>> ScrapeAsync(ScrapeTarget target, SearchCategory category, Action<ScrapeProgress> report, CancellationToken cancellationToken)
    {
        var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        if (category.LastScraped is { } lastScraped && lastScraped >= today.AddDays(-7) && lastScraped <= today)
        {
            ScrapeLog.CategoryScrapedRecently(logger, category.Name);
            report(new ScrapeProgress(category.Name, category.LastPageVisited, category.TotalPages, 0));
            return new Ok<int, CategoryFailure>(0);
        }

        var complete = category.LastPageVisited >= category.TotalPages;
        var startPage = category.LastPageVisited > 0 && !complete ? category.LastPageVisited + 1 : 1;
        var first = await FetchAsync(target, category, startPage, cancellationToken);
        if (first is not Ok<SearchPage, ScraperError> { Value: var page }) return Failed(first, 0);

        var unchanged = page.Meta.Total == category.LastKnownImageCount && page.Meta.LastPage == category.TotalPages;
        if (complete && unchanged)
        {
            ScrapeLog.CategorySkipped(logger, category.Name);
            report(new ScrapeProgress(category.Name, category.LastPageVisited, category.TotalPages, 0));
            return await MarkScrapedAsync(0);
        }

        if (startPage > 1 && !unchanged)
        {
            startPage = 1;
            first = await FetchAsync(target, category, startPage, cancellationToken);
            if (first is not Ok<SearchPage, ScraperError> { Value: var restarted }) return Failed(first, 0);
            page = restarted;
        }

        var downloaded = 0;
        var progressHeld = false;
        for (var number = startPage; ; number++)
        {
            var savedOnPage = 0;
            var outcome = await ingestion.IngestPageAsync(target, page.Data, path => report(new ScrapeProgress(category.Name, number, page.Meta.LastPage, downloaded + ++savedOnPage, path)), cancellationToken);
            downloaded += outcome.Downloaded;
            // Once a page is incomplete, later pages save nothing, so the next run resumes at the page that must be retried.
            progressHeld |= !outcome.Complete;
            if (!progressHeld && await store.SaveProgressAsync(category.TagId, page.Meta.Total, number, page.Meta.LastPage, cancellationToken) is Fail<Unit, ScraperError> notSaved)
                return Failed(notSaved, downloaded);

            ScrapeLog.PageDone(logger, category.Name, number, page.Meta.LastPage, outcome.Downloaded);
            report(new ScrapeProgress(category.Name, number, page.Meta.LastPage, downloaded));
            if (number >= page.Meta.LastPage) return await MarkScrapedAsync(downloaded);

            await pacing.WaitAsync(cancellationToken);
            var next = await FetchAsync(target, category, number + 1, cancellationToken);
            if (next is not Ok<SearchPage, ScraperError> { Value: var nextPage }) return Failed(next, downloaded);
            page = nextPage;
        }

        async Task<Result<int, CategoryFailure>> MarkScrapedAsync(int downloaded)
            => await store.SaveScrapedOnAsync(category.TagId, today, cancellationToken) is Fail<Unit, ScraperError> notSaved ? Failed(notSaved, downloaded) : new Ok<int, CategoryFailure>(downloaded);
    }

    private Task<Result<SearchPage, ScraperError>> FetchAsync(ScrapeTarget target, SearchCategory category, int page, CancellationToken cancellationToken)
    {
        var settings = target.Settings;
        var url = new Uri(target.Site, string.Create(CultureInfo.InvariantCulture, $"{settings.SearchStringPrefix}{category.TagId.Value}{settings.SearchStringSuffix}{page}"));

        return client.GetPageAsync(url, settings.ApiKey, cancellationToken);
    }

    private static Fail<int, CategoryFailure> Failed<T>(Result<T, ScraperError> failed, int downloaded)
        => new(new CategoryFailure(((Fail<T, ScraperError>)failed).Error.Reason, downloaded));

    private sealed record CategoryFailure(string Reason, int Downloaded);
}
