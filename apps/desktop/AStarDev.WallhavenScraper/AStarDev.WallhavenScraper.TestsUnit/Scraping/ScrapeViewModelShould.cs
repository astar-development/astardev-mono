using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class ScrapeViewModelShould : ScrapeFixture
{
    [Fact]
    public async Task RunTheTickedModesEvenWhenTheyAreNotSaved()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        _ = Wallhaven.WithPage(1, total: 0, lastPage: 1);
        var saved = new ScraperConfiguration(Settings with { RunHot = false, RunTop = true, RunCategories = false }, [], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names);
        var store = Substitute.For<IScraperStore>();
        store.LoadAsync(Arg.Any<CancellationToken>()).Returns(_ => new Ok<ScraperConfiguration, ScraperError>(saved));
        store.SaveAsync(Arg.Any<ScraperConfiguration>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            saved = call.Arg<ScraperConfiguration>();

            return new Ok<Unit, ScraperError>(Unit.Instance);
        });
        var localisation = LocalisationService.Load(typeof(ScrapeViewModel).Assembly, "en-GB");
        var settings = new SettingsViewModel(store, localisation, NullLogger<SettingsViewModel>.Instance);
        await settings.LoadAsync(cancellationToken);
        var scrape = new ScrapeViewModel(store, SearchOrchestrator(), settings, localisation, NullLogger<ScrapeViewModel>.Instance);

        settings.RunTop = false;
        settings.RunHot = true;
        await scrape.RunCommand.ExecuteAsync(null);

        Wallhaven.Requests.Select(uri => uri.Query).ShouldAllBe(query => query.Contains("sorting=hot"));
        Wallhaven.Requests.ShouldNotBeEmpty();
        settings.RunHot.ShouldBeTrue();
        settings.RunTop.ShouldBeFalse();
    }
}
