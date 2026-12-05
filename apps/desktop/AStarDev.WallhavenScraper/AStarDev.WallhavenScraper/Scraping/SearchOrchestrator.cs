using AStarDev.WallhavenScraper.Configuration;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>One scrape run: the modes turned on in <see cref="ScraperSettings"/>, always in the order Hot, Top, Categories. A cancellation stops the whole run.</summary>
/// <param name="lists">Runs Hot and Top.</param>
/// <param name="categories">Runs Categories.</param>
internal sealed class SearchOrchestrator(HotAndTopScrape lists, CategoryScrape categories)
{
    /// <summary>Runs each selected mode in turn; a mode that fails is counted and the next one still runs.</summary>
    /// <returns>The run's downloads and failed searches over every mode.</returns>
    public async Task<ScrapeSummary> RunAsync(ScraperConfiguration configuration, Action<ScrapeProgress> report, CancellationToken cancellationToken)
    {
        var settings = configuration.Settings;
        var total = new ScrapeSummary(0, 0);
        if (settings.RunHot) total = Add(total, await lists.RunAsync(configuration, ListMode.Hot, Offset(total), cancellationToken));
        if (settings.RunTop) total = Add(total, await lists.RunAsync(configuration, ListMode.Top, Offset(total), cancellationToken));
        if (settings.RunCategories) total = Add(total, await categories.RunAsync(configuration, Offset(total), cancellationToken));

        return total;

        Action<ScrapeProgress> Offset(ScrapeSummary before) => progress => report(progress with { Downloaded = before.Downloaded + progress.Downloaded });
    }

    private static ScrapeSummary Add(ScrapeSummary total, ScrapeSummary mode) => new(total.Downloaded + mode.Downloaded, total.FailedCategories + mode.FailedCategories);
}
