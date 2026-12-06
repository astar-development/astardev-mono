using System.Runtime.CompilerServices;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace AStarDev.WallhavenScraper.TestsIntegration.Database;

public sealed class ScraperDatabaseShould : IDisposable
{
    private readonly string databasePath = Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db");

    [Fact]
    public async Task SaveAndReloadSearchProgress()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = new ScraperDatabase(databasePath);
        (await database.MigrateAsync(cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        var saved = new ScraperConfiguration(
            new ScraperSettings("https://wallhaven.example.test/", "search?q=id:", "&page=", "toplist?page=", "/root", "/save", "/base", "/famous", new ApiKey("made-up-key"), RunHot: true, RunTop: true, RunCategories: false),
            [new SearchCategory(new WallhavenTagId(101), "Test Landscapes", 480, 12, 20, true), new SearchCategory(new WallhavenTagId(202), "Test Cities", 48, 2, 2, false)],
            ["Test People", "Test Figures"],
            ["Test Person"]);

        (await new ScraperStore(database).SaveAsync(saved, cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        var reloaded = (await new ScraperStore(database).LoadAsync(cancellationToken)).ShouldBeOfType<Ok<ScraperConfiguration, ScraperError>>().Value;

        reloaded.Settings.ShouldBe(saved.Settings);
        reloaded.SearchCategories.ShouldBe(saved.SearchCategories, ignoreOrder: true);
        reloaded.PersonCategories.ShouldBe(saved.PersonCategories, ignoreOrder: true);
        reloaded.FamousPeople.ShouldBe(saved.FamousPeople, ignoreOrder: true);
    }

    [Fact]
    public async Task SeedThePersonCategoriesAndFamousPeopleOnANewDatabase()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = new ScraperDatabase(databasePath);
        _ = await database.MigrateAsync(cancellationToken);

        var loaded = (await new ScraperStore(database).LoadAsync(cancellationToken)).ShouldBeOfType<Ok<ScraperConfiguration, ScraperError>>().Value;

        loaded.PersonCategories.ShouldBe(PersonCategoryDefaults.Names, ignoreOrder: true);
        loaded.FamousPeople.ShouldBe(FamousPeopleDefaults.Names, ignoreOrder: true);
        loaded.Settings.ShouldBe(ScraperConfiguration.Empty.Settings);
    }

    [Theory]
    [InlineData("/search?q=id:", "/api/v1/search?q=id:")]
    [InlineData("search?q=id:", "api/v1/search?q=id:")]
    [InlineData("/api/v1/search?q=id:", "/api/v1/search?q=id:")]
    public async Task RewriteStoredWebSearchPathsToTheApi(string stored, string expected)
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var database = new ScraperDatabase(databasePath);
        await using (var context = database.CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("20261205215040_AddFamousPeople", cancellationToken);
            _ = await context.Database.ExecuteSqlAsync(
                FormattableStringFactory.Create(
                    "INSERT INTO Settings (Id, BaseUrl, SearchStringPrefix, SearchStringSuffix, TopWallpapers, RootDirectory, BaseSaveDirectory, BaseDirectory, "
                    + "BaseDirectoryFamous, ApiKey, RunCategories, RunHot, RunTop) "
                    + "VALUES ({0}, 'https://wallhaven.example.test', {1}, '&page=', {2}, '', '', '', '', '', 1, 0, 0)",
                    ScraperDbContext.SettingsRow,
                    stored,
                    stored + "&sorting=toplist&page="),
                cancellationToken);
        }

        (await database.MigrateAsync(cancellationToken)).ShouldBeOfType<Ok<Unit, ScraperError>>();

        var settings = (await new ScraperStore(database).LoadAsync(cancellationToken)).ShouldBeOfType<Ok<ScraperConfiguration, ScraperError>>().Value.Settings;
        settings.SearchStringPrefix.ShouldBe(expected);
        settings.TopWallpapers.ShouldBe($"{expected}&sorting=toplist&page=");
        settings.SearchStringSuffix.ShouldBe("&page=");
    }

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        File.Delete(databasePath);
    }
}
