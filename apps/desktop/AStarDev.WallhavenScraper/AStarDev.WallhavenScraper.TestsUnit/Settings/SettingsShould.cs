using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Settings;
using NSubstitute;

namespace AStarDev.WallhavenScraper.TestsUnit.Settings;

public sealed class SettingsShould : IDisposable
{
    private const string StoredKey = "made-up-stored-key";
    private const string EnteredKey = "made-up-entered-key";

    private readonly string exportPath = Path.Combine(Path.GetTempPath(), $"scraper-export-{Guid.NewGuid():N}.json");
    private readonly CapturingLogger<SettingsViewModel> logger = new();
    private readonly IScraperStore store = Substitute.For<IScraperStore>();

    [Fact]
    public async Task NeverLogTheApiKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var stored = new ScraperConfiguration(
            new ScraperSettings("https://wallhaven.example.test/", "", "", "", "/root", "", "", "/famous", new ApiKey(StoredKey)),
            [new SearchCategory(new WallhavenTagId(1), "Test Category", 0, 0, 0, true)],
            ["Test People"],
            ["Test Person"]);
        store.LoadAsync(Arg.Any<CancellationToken>()).Returns(new Ok<ScraperConfiguration, ScraperError>(stored));
        store.SaveAsync(Arg.Any<ScraperConfiguration>(), Arg.Any<CancellationToken>()).Returns(
            new Ok<Unit, ScraperError>(Unit.Instance),
            new Fail<Unit, ScraperError>(new ScraperError("disk full")));
        var settings = new SettingsViewModel(store, LocalisationService.Load(typeof(SettingsViewModel).Assembly, "en-GB"), logger);

        await settings.LoadAsync(cancellationToken);
        settings.ApiKey = EnteredKey;
        await settings.SaveAsync(cancellationToken);
        await settings.SaveAsync(cancellationToken);
        settings.IncludeApiKeyInExport = true;
        await settings.ExportAsync(exportPath, cancellationToken);
        await settings.ImportAsync(exportPath, cancellationToken);
        await settings.ImportAsync(Path.Combine(Path.GetTempPath(), $"missing-{Guid.NewGuid():N}.json"), cancellationToken);

        logger.Entries.ShouldNotBeEmpty();
        logger.Entries.ShouldAllBe(entry => !entry.Contains(StoredKey) && !entry.Contains(EnteredKey));
        settings.Status.ShouldNotContain(EnteredKey);
        new ApiKey(EnteredKey).ToString().ShouldNotContain(EnteredKey);
        stored.ToString().ShouldNotContain(StoredKey);
    }

    [Fact]
    public async Task KeepTheStoredApiKeyWhenAnImportHasNone()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "legacy-scrape-configuration.json");
        store.LoadAsync(Arg.Any<CancellationToken>()).Returns(new Ok<ScraperConfiguration, ScraperError>(ScraperConfiguration.Empty with { Settings = ScraperConfiguration.Empty.Settings with { ApiKey = new ApiKey(StoredKey) } }));
        store.SaveAsync(Arg.Any<ScraperConfiguration>(), Arg.Any<CancellationToken>()).Returns(new Ok<Unit, ScraperError>(Unit.Instance));
        var settings = new SettingsViewModel(store, LocalisationService.Load(typeof(SettingsViewModel).Assembly, "en-GB"), logger);
        await settings.LoadAsync(cancellationToken);

        await settings.ImportAsync(fixture, cancellationToken);

        await store.Received(1).SaveAsync(Arg.Is<ScraperConfiguration>(saved => saved.Settings.ApiKey == new ApiKey(StoredKey) && saved.SearchCategories.Count == 2 && saved.PersonCategories.SequenceEqual(PersonCategoryDefaults.Names)), Arg.Any<CancellationToken>());
        settings.SearchCategories.Count.ShouldBe(2);
    }

    [Fact]
    public async Task ImportValidCategoriesAndReportCategoriesWithInvalidTagIds()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        File.WriteAllText(exportPath, """
            {
              "scrapeConfiguration": {
                "searchConfiguration": {
                  "searchCategories": [
                    { "id": 101, "name": "Valid" },
                    { "id": 9223372036854775808, "name": "Too large" }
                  ]
                }
              }
            }
            """);
        store.SaveAsync(Arg.Any<ScraperConfiguration>(), Arg.Any<CancellationToken>()).Returns(new Ok<Unit, ScraperError>(Unit.Instance));
        var settings = new SettingsViewModel(store, LocalisationService.Load(typeof(SettingsViewModel).Assembly, "en-GB"), logger);

        await settings.ImportAsync(exportPath, cancellationToken);

        await store.Received(1).SaveAsync(
            Arg.Is<ScraperConfiguration>(saved => saved.SearchCategories.SequenceEqual(new[] { new SearchCategory(new WallhavenTagId(101), "Valid", 0, 0, 0, true) })),
            cancellationToken);
        settings.Status.ShouldContain("skipped 1 with invalid tag IDs");
    }

    [Fact]
    public async Task NotSaveOrImportWhileAScrapeRuns()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var fixture = Path.Combine(AppContext.BaseDirectory, "Fixtures", "legacy-scrape-configuration.json");
        var settings = new SettingsViewModel(store, LocalisationService.Load(typeof(SettingsViewModel).Assembly, "en-GB"), logger) { IsScrapeRunning = true };

        await settings.SaveAsync(cancellationToken);
        await settings.ImportAsync(fixture, cancellationToken);

        settings.SaveCommand.CanExecute(null).ShouldBeFalse();
        await store.DidNotReceive().SaveAsync(Arg.Any<ScraperConfiguration>(), Arg.Any<CancellationToken>());
    }

    public void Dispose() => File.Delete(exportPath);
}
