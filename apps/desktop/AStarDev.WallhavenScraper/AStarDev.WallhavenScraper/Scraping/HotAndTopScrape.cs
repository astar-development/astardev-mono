using System.Globalization;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>A Wallhaven list that is scraped from page 1 every run.</summary>
internal enum ListMode
{
    /// <summary>Wallhaven's hot list, saved under <c>hot-wallpapers</c>.</summary>
    Hot,

    /// <summary>Wallhaven's toplist of the last month, saved under <c>top-wallpapers</c>.</summary>
    Top
}

/// <summary>
/// Runs Hot or Top mode. Hot is Wallhaven's hot list; Top is the saved <see cref="ScraperSettings.TopWallpapers"/> search. The list always starts at page 1 and runs to the last page Wallhaven reports. No progress is kept; wallpapers seen before
/// are skipped because their ids are known. Each page goes through <see cref="WallpaperIngestion"/>, so the ignore, famous and naming rules are those of Categories.
/// </summary>
/// <param name="client">Reads list pages.</param>
/// <param name="ingestion">Ingests each page.</param>
/// <param name="pacing">The pause between pages.</param>
/// <param name="logger">Records pages and failures.</param>
internal sealed class HotAndTopScrape(WallhavenClient client, WallpaperIngestion ingestion, ScrapePacing pacing, ILogger<HotAndTopScrape> logger)
{
    /// <summary>The Hot list of people at every purity without AI art, as the Categories search filters; ends with the page parameter.</summary>
    public const string HotSearch = "api/v1/search?categories=001&purity=111&sorting=hot&ai_art_filter=0&page=";

    /// <summary>Scrapes <paramref name="mode"/> from page 1. A failed page fetch stops the list and counts as one failed search; a cancellation is thrown.</summary>
    public async Task<ScrapeSummary> RunAsync(ScraperConfiguration configuration, ListMode mode, Action<ScrapeProgress> report, CancellationToken cancellationToken)
    {
        var name = mode == ListMode.Hot ? "Hot Wallpapers" : "Top Wallpapers";
        if (!Uri.TryCreate(configuration.Settings.BaseUrl, UriKind.Absolute, out _))
        {
            ScrapeLog.ListFailed(logger, name, "The site address is not an absolute URL.");
            return new ScrapeSummary(default, 1);
        }

        var target = new ScrapeTarget(configuration.Settings, configuration.PersonCategories, configuration.FamousPeople, name);
        var search = mode == ListMode.Hot ? HotSearch : configuration.Settings.TopWallpapers;
        if (string.IsNullOrWhiteSpace(search))
        {
            ScrapeLog.ListFailed(logger, name, "No Top wallpapers search path is set.");
            return new ScrapeSummary(default, 1);
        }


        var counts = new ScrapeCounts();
        for (var number = 1; ; number++)
        {
            if (number > 1) await pacing.WaitAsync(cancellationToken);
            var fetched = await client.GetPageAsync(new Uri(target.Site, string.Create(CultureInfo.InvariantCulture, $"{search}{number}")), configuration.Settings.ApiKey, cancellationToken);
            if (fetched is Fail<SearchPage, ScraperError> failure)
            {
                ScrapeLog.ListFailed(logger, name, failure.Error.Reason);
                return new ScrapeSummary(counts, 1);
            }

            var page = ((Ok<SearchPage, ScraperError>)fetched).Value;
            // An incomplete page needs no special handling: nothing is saved, and its failed wallpapers are tried again next run.
            var savedOnPage = 0;
            var outcome = await ingestion.IngestPageAsync(target, page.Data, path => report(new ScrapeProgress(name, number, page.Meta.LastPage, counts + new ScrapeCounts(Downloaded: ++savedOnPage), path)), cancellationToken);
            counts += outcome.Counts;
            ScrapeLog.ListPageDone(logger, name, number, page.Meta.LastPage, outcome.Counts.Downloaded);
            report(new ScrapeProgress(name, number, page.Meta.LastPage, counts));
            if (number >= page.Meta.LastPage) return new ScrapeSummary(counts, 0);
        }
    }
}
