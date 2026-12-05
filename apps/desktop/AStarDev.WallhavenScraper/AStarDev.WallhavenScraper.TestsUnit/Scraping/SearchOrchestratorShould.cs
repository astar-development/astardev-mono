using AStarDev.WallhavenScraper.Configuration;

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

    private IEnumerable<string> Searches() => Wallhaven.Requests.Select(uri => uri.Query switch
    {
        var query when query.Contains("sorting=hot") => "hot",
        var query when query.Contains("sorting=toplist") => "top",
        var query when query.Contains("q=id:101") => "categories",
        var query => query
    });
}
