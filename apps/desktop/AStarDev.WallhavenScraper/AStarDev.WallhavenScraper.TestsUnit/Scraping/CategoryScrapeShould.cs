using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class CategoryScrapeShould : ScrapeFixture
{
    private static readonly WallhavenTagId tagId = new(101);

    [Fact]
    public async Task SkipACompleteUnchangedCategory()
    {
        _ = Wallhaven.WithPage(1, total: 288, lastPage: 12, "aaa111");

        var summary = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 288, 12, 12, true)), _ => { }, TestContext.Current.CancellationToken);

        // One search request is the only way to learn whether Wallhaven's total changed; nothing past it is fetched.
        Wallhaven.Requests.ShouldHaveSingleItem().AbsolutePath.ShouldBe("/api/v1/search");
        Store.SavedProgress.ShouldBeEmpty();
        Store.Scraped.ShouldBe([(tagId, Today)]);
        summary.Counts.Downloaded.ShouldBe(0);
    }

    [Fact]
    public async Task SkipACategoryScrapedWithinTheLastSevenDaysWithoutSearching()
    {
        var reports = new List<ScrapeProgress>();

        var summary = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 288, 5, 12, true, Today.AddDays(-6))), reports.Add, TestContext.Current.CancellationToken);

        Wallhaven.Requests.ShouldBeEmpty();
        Store.SavedProgress.ShouldBeEmpty();
        Store.Scraped.ShouldBeEmpty();
        reports.ShouldBe([new ScrapeProgress("Test Landscapes", 5, 12, default)]);
        summary.ShouldBe(new ScrapeSummary(default, 0));
    }

    [Fact]
    public async Task SkipACategoryScrapedExactlySevenDaysAgo()
    {
        var summary = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 288, 5, 12, true, Today.AddDays(-7))), _ => { }, TestContext.Current.CancellationToken);

        Wallhaven.Requests.ShouldBeEmpty();
        summary.ShouldBe(new ScrapeSummary(default, 0));
    }

    [Fact]
    public async Task SearchACategoryLastScrapedMoreThanSevenDaysAgo()
    {
        _ = Wallhaven.WithPage(1, total: 0, lastPage: 1);

        _ = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 0, 0, 0, true, Today.AddDays(-8))), _ => { }, TestContext.Current.CancellationToken);

        Wallhaven.Requests.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task RecordTodayOnlyWhenACategoryReachesItsLastPage()
    {
        _ = Wallhaven.WithPage(1, total: 2, lastPage: 2, "ddd111").WithTags("ddd111", (1, "beach", "Nature"));

        var summary = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 0, 0, 0, true)), _ => { }, TestContext.Current.CancellationToken);

        // Page 2 is not served, so the category stops on a failure and is searched again on the next run today.
        summary.FailedCategories.ShouldBe(1);
        Store.Scraped.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReportEachSavedFileWithTheRunningDownloadCount()
    {
        _ = Wallhaven.WithPage(1, total: 2, lastPage: 2, "ccc111")
            .WithPage(2, total: 2, lastPage: 2, "ccc222")
            .WithTags("ccc111", (1, "beach", "Nature"))
            .WithTags("ccc222", (1, "beach", "Nature"));
        var reports = new List<ScrapeProgress>();

        _ = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 0, 0, 0, true)), reports.Add, TestContext.Current.CancellationToken);

        var folder = Path.Combine(Settings.BaseDirectory, "test-landscapes");
        reports.ShouldBe([
            new ScrapeProgress("Test Landscapes", 1, 2, new ScrapeCounts(Downloaded: 1), Path.Combine(folder, "ccc111.jpg")),
            new ScrapeProgress("Test Landscapes", 1, 2, new ScrapeCounts(Downloaded: 1)),
            new ScrapeProgress("Test Landscapes", 2, 2, new ScrapeCounts(Downloaded: 2), Path.Combine(folder, "ccc222.jpg")),
            new ScrapeProgress("Test Landscapes", 2, 2, new ScrapeCounts(Downloaded: 2))]);
    }

    [Fact]
    public async Task RestartAtPageOneWhenTheTotalChanged()
    {
        _ = Wallhaven.WithPage(6, total: 30, lastPage: 2)
            .WithPage(1, total: 30, lastPage: 2, "bbb222")
            .WithPage(2, total: 30, lastPage: 2)
            .WithTags("bbb222", (1, "beach", "Nature"));

        var summary = await CategoryScrape().RunAsync(Configuration(new SearchCategory(tagId, "Test Landscapes", 480, 5, 20, true, Today.AddDays(-8))), _ => { }, TestContext.Current.CancellationToken);

        Wallhaven.SearchedPages.ShouldBe([6, 1, 2]);
        Store.SavedProgress.ShouldBe([(tagId, 30, 1, 2), (tagId, 30, 2, 2)]);
        Store.Scraped.ShouldBe([(tagId, Today)]);
        summary.Counts.Downloaded.ShouldBe(1);
    }

    [Fact]
    public async Task FailEachCategoryButRunTheNextWhenTheSearchPathIsWallhavensWebPage()
    {
        var configuration = new ScraperConfiguration(
            Settings with { SearchStringPrefix = "search?q=id:" },
            [new SearchCategory(tagId, "Test Landscapes", 0, 0, 0, true), new SearchCategory(new WallhavenTagId(202), "Test Cities", 0, 0, 0, true)],
            PersonCategoryDefaults.Names,
            FamousPeopleDefaults.Names);

        var summary = await CategoryScrape().RunAsync(configuration, _ => { }, TestContext.Current.CancellationToken);

        Wallhaven.Requests.Count(uri => uri.AbsolutePath == "/search").ShouldBe(2);
        summary.FailedCategories.ShouldBe(2);
    }

    private ScraperConfiguration Configuration(SearchCategory category) => new(Settings, [category], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names);
}
