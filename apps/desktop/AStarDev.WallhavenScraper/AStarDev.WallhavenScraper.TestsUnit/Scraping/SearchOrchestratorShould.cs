using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class SearchOrchestratorShould : ScrapeFixture
{
    [Fact]
    public async Task RunSelectedModesInOrder()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _ = Wallhaven.WithPage(1, total: 0, lastPage: 1);
        var category = new SearchCategory(new WallhavenTagId(101), "Test Landscapes", 0, 0, 0, true);

        _ = await SearchOrchestrator().RunAsync(new ScraperConfiguration(Settings with { RunHot = true, RunTop = true, RunCategories = true }, [category], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names), _ => { }, cancellationToken);
        var allModes = Searches().ToList();
        Wallhaven.Requests.Clear();
        _ = await SearchOrchestrator().RunAsync(new ScraperConfiguration(Settings with { RunHot = false, RunTop = true, RunCategories = false }, [category], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names), _ => { }, cancellationToken);

        allModes.ShouldBe(["hot", "top", "categories"]);
        Searches().ShouldBe(["top"]);
    }

    [Fact]
    public async Task AddTheCountsOfEveryMode()
    {
        _ = Store.Downloaded.Add(new WallpaperId("known1"));
        Store.TagFlags[new WallhavenTagId(7)] = new TagFlag(new WallhavenTagId(7), "watermark", "Other", true, false, false);
        // The fake serves this page to Hot, Top and the category alike; fail1 has no tags, so it fails in every mode.
        _ = Wallhaven.WithPage(1, total: 4, lastPage: 1, "new1", "known1", "ign1", "fail1").WithTags("new1", (1, "beach", "Nature")).WithTags("ign1", (7, "watermark", "Other"));
        var category = new SearchCategory(new WallhavenTagId(101), "Test Landscapes", 0, 0, 0, true);
        var reports = new List<ScrapeProgress>();

        var summary = await SearchOrchestrator().RunAsync(new ScraperConfiguration(Settings with { RunHot = true, RunTop = true, RunCategories = true }, [category], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names), reports.Add, TestContext.Current.CancellationToken);

        // Hot downloads new1 and ignores ign1; Top and the category then skip new1, known1 and ign1.
        summary.Counts.ShouldBe(new ScrapeCounts(Downloaded: 1, Skipped: 7, Ignored: 1, Failed: 3));
        reports[^1].Counts.ShouldBe(summary.Counts);
    }

    private IEnumerable<string> Searches() => Wallhaven.Requests.Select(uri => uri.Query switch
    {
        var query when query.Contains("sorting=hot") => "hot",
        var query when query.Contains("sorting=toplist") => "top",
        var query when query.Contains("q=id:101") => "categories",
        var query => query
    });
}
