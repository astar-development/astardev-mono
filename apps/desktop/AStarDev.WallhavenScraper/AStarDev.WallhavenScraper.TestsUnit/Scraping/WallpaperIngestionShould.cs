using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class WallpaperIngestionShould : ScrapeFixture
{
    [Fact]
    public async Task SkipAKnownWallpaperId()
    {
        _ = Store.Downloaded.Add(new WallpaperId("known1"));
        _ = Store.Ignored.Add(new WallpaperId("ignored1"));
        _ = Wallhaven.WithTags("new1", (1, "beach", "Nature"));

        var outcome = await Ingestion().IngestPageAsync(Target(), [Wallpaper("known1"), Wallpaper("ignored1"), Wallpaper("new1")], _ => { }, TestContext.Current.CancellationToken);

        outcome.ShouldBe(new PageOutcome(true, 1));
        Wallhaven.Requests.ShouldNotContain(uri => uri.AbsoluteUri.Contains("known1") || uri.AbsoluteUri.Contains("ignored1"));
        Store.Downloaded.ShouldContain(new WallpaperId("new1"));
        SavedFiles.ShouldHaveSingleItem().ShouldBe(Path.Combine(Settings.BaseDirectory, "test-category", "new1.jpg"));
    }

    [Fact]
    public async Task SkipAndRememberAWallpaperWithAnIgnoredTag()
    {
        Store.TagFlags[new WallhavenTagId(7)] = new TagFlag(new WallhavenTagId(7), "watermark", "Other", true, false, false);
        _ = Wallhaven.WithTags("ign1", (7, "watermark", "Other"), (8, "beach", "Nature"));

        var outcome = await Ingestion().IngestPageAsync(Target(), [Wallpaper("ign1")], _ => { }, TestContext.Current.CancellationToken);

        outcome.ShouldBe(new PageOutcome(true, 0));
        Store.Ignored.ShouldContain(new WallpaperId("ign1"));
        Store.Downloaded.ShouldBeEmpty();
        Wallhaven.Requests.ShouldNotContain(new Uri(FakeWallhaven.ImageUrl("ign1")));
        SavedFiles.ShouldBeEmpty();
    }

    [Fact]
    public async Task ReportEachSavedFileButNotTheSkippedOnes()
    {
        _ = Store.Downloaded.Add(new WallpaperId("known1"));
        Store.TagFlags[new WallhavenTagId(7)] = new TagFlag(new WallhavenTagId(7), "watermark", "Other", true, false, false);
        _ = Wallhaven.WithTags("ign1", (7, "watermark", "Other")).WithTags("new1", (1, "beach", "Nature")).WithTags("new2", (1, "beach", "Nature"));
        var saved = new List<string>();

        _ = await Ingestion().IngestPageAsync(Target(), [Wallpaper("known1"), Wallpaper("new1"), Wallpaper("ign1"), Wallpaper("new2")], saved.Add, TestContext.Current.CancellationToken);

        saved.ShouldBe([Path.Combine(Settings.BaseDirectory, "test-category", "new1.jpg"), Path.Combine(Settings.BaseDirectory, "test-category", "new2.jpg")]);
    }

    private ScrapeTarget Target() => new(Settings, PersonCategoryDefaults.Names, FamousPeopleDefaults.Names, "Test Category");

    private static SearchWallpaper Wallpaper(string id) => new(id, "image/jpeg", FakeWallhaven.ImageUrl(id));
}
