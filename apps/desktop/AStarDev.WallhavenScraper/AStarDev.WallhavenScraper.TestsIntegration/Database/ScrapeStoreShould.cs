using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Data.Sqlite;

namespace AStarDev.WallhavenScraper.TestsIntegration.Database;

public sealed class ScrapeStoreShould : IDisposable
{
    private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task RecordKnownWallpapersTagFlagsAndProgress()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = new ScraperDatabase(databasePath);
        _ = await database.MigrateAsync(cancellationToken);
        var category = new SearchCategory(new WallhavenTagId(101), "Test Landscapes", 0, 0, 0, true);
        _ = await new ScraperStore(database).SaveAsync(ScraperConfiguration.Empty with { SearchCategories = [category] }, cancellationToken);
        var store = new ScrapeStore(database);
        var flag = new TagFlag(new WallhavenTagId(7), "Jane Doe", "Models", false, false, true);

        (await store.RecordDownloadedAsync(new WallpaperId("down1"), cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        (await store.RecordIgnoredAsync(new WallpaperId("ign1"), cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        (await store.SaveTagFlagsAsync([flag], cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        (await store.SaveTagFlagsAsync([flag with { Name = "Jane Roe", Ignore = true }], cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        (await store.SaveProgressAsync(category.TagId, 48, 2, 2, cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();

        (await store.FindKnownAsync([new WallpaperId("down1"), new WallpaperId("ign1"), new WallpaperId("new1")], cancellationToken))
            .ShouldBeOfType<Ok<IReadOnlySet<WallpaperId>, ScraperError>>().Value.ShouldBe([new WallpaperId("down1"), new WallpaperId("ign1")], ignoreOrder: true);
        (await store.LoadTagFlagsAsync([new WallhavenTagId(7), new WallhavenTagId(8)], cancellationToken))
            .ShouldBeOfType<Ok<IReadOnlyDictionary<WallhavenTagId, TagFlag>, ScraperError>>().Value.Values.ShouldBe([flag with { Name = "Jane Roe", Ignore = true }]);
        (await new ScraperStore(database).LoadAsync(cancellationToken)).ShouldBeOfType<Ok<ScraperConfiguration, ScraperError>>()
            .Value.SearchCategories.ShouldBe([category with { LastKnownImageCount = 48, LastPageVisited = 2, TotalPages = 2 }]);
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(databasePath);
    }
}
