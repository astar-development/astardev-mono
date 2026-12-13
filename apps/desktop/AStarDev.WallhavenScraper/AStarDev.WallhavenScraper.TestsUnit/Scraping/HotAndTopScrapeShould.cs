using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class HotAndTopScrapeShould : ScrapeFixture
{
    [Fact]
    public async Task AlwaysStartAtPageOne()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _ = Wallhaven.WithPage(1, total: 48, lastPage: 2, "hot111")
            .WithPage(2, total: 48, lastPage: 2, "top222")
            .WithTags("hot111", (1, "beach", "Nature"))
            .WithTags("top222", (2, "Jane Doe", "Models"));
        var configuration = new ScraperConfiguration(Settings, [], PersonCategoryDefaults.Names, ["Jane Doe"]);

        var hot = await HotAndTopScrape().RunAsync(configuration, ListMode.Hot, _ => { }, cancellationToken);
        var top = await HotAndTopScrape().RunAsync(configuration, ListMode.Top, _ => { }, cancellationToken);

        // Top runs the saved TopWallpapers search. Hot and Top keep no progress: the second run starts at page 1 again, and its wallpapers are skipped only because they are known.
        Wallhaven.SearchedPages.ShouldBe([1, 2, 1, 2]);
        Wallhaven.Requests.First().Query.ShouldContain("sorting=hot");
        Wallhaven.Requests.Last(uri => uri.AbsolutePath == "/api/v1/search").Query.ShouldContain("sorting=toplist&topRange=1Y");
        Store.SavedProgress.ShouldBeEmpty();
        hot.Counts.Downloaded.ShouldBe(2);
        top.Counts.Downloaded.ShouldBe(0);
        SavedFiles.ShouldBe([Path.Combine(Settings.BaseDirectory, "hot-wallpapers", "hot111.jpg"), Path.Combine(Settings.BaseDirectoryFamous, "jane-doe", "hot-wallpapers", "Jane_Doe_top222.jpg")], ignoreOrder: true);
    }

    [Fact]
    public async Task SaveTopWallpapersUnderTheTopFolder()
    {
        _ = Wallhaven.WithPage(1, total: 1, lastPage: 1, "top333").WithTags("top333", (1, "beach", "Nature"));

        _ = await HotAndTopScrape().RunAsync(new ScraperConfiguration(Settings, [], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names), ListMode.Top, _ => { }, TestContext.Current.CancellationToken);

        SavedFiles.ShouldHaveSingleItem().ShouldBe(Path.Combine(Settings.BaseDirectory, "top-wallpapers", "top333.jpg"));
    }

    [Fact]
    public async Task ReportEachSavedFileWithTheRunningDownloadCount()
    {
        _ = Store.Downloaded.Add(new WallpaperId("known1"));
        _ = Wallhaven.WithPage(1, total: 3, lastPage: 1, "hot111", "known1", "hot222")
            .WithTags("hot111", (1, "beach", "Nature"))
            .WithTags("hot222", (1, "beach", "Nature"));
        var reports = new List<ScrapeProgress>();

        _ = await HotAndTopScrape().RunAsync(new ScraperConfiguration(Settings, [], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names), ListMode.Hot, reports.Add, TestContext.Current.CancellationToken);

        // Downloads are reported as they happen; the page's other counts arrive with its end-of-page report.
        var folder = Path.Combine(Settings.BaseDirectory, "hot-wallpapers");
        reports.ShouldBe([
            new ScrapeProgress("Hot Wallpapers", 1, 1, new ScrapeCounts(Downloaded: 1), Path.Combine(folder, "hot111.jpg")),
            new ScrapeProgress("Hot Wallpapers", 1, 1, new ScrapeCounts(Downloaded: 2), Path.Combine(folder, "hot222.jpg")),
            new ScrapeProgress("Hot Wallpapers", 1, 1, new ScrapeCounts(Downloaded: 2, Skipped: 1))]);
    }
}
