using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Application;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using AStarDev.WallhavenScraper.TagFlags;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AStarDev.WallhavenScraper.TestsUnit.Application;

public sealed class MainWindowViewModelShould : IDisposable
{
    private static readonly TagFlag beach = new(new WallhavenTagId(1), "beach", "Nature", false, false, false);
    private static readonly TagFlag janeDoe = new(new WallhavenTagId(2), "Jane Doe", "Models", false, true, true);

    private readonly IHost host = App.CreateHost(Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db"));
    private readonly IScrapeStore store = Substitute.For<IScrapeStore>();

    [Fact]
    public void ListFourDestinationsWithRunSelected()
    {
        var window = Create();

        window.Destinations.Select(destination => destination.Page).ShouldBe([NavigationPage.Run, NavigationPage.Categories, NavigationPage.Tags, NavigationPage.Settings]);
        window.Destinations.ShouldAllBe(destination => destination.Glyph.Length > 0 && destination.Title.Length > 0);
        window.SelectedDestination.ShouldNotBeNull().Page.ShouldBe(NavigationPage.Run);
    }

    [Fact]
    public void ReloadTheTagsWhenTheTagsPageIsShown()
    {
        store.LoadAllTagFlagsAsync(Arg.Any<CancellationToken>()).Returns(
            new Ok<IReadOnlyList<TagFlag>, ScraperError>([beach]),
            new Ok<IReadOnlyList<TagFlag>, ScraperError>([beach, janeDoe]));
        var window = Create();
        var tags = window.Destinations.Single(destination => destination.Page == NavigationPage.Tags);
        window.SelectedDestination = tags;
        window.TagFlags.Tags.Select(tag => tag.Name).ShouldBe(["beach"]);

        // A scrape stores Jane Doe while another page is shown.
        window.SelectedDestination = window.Destinations[0];
        window.SelectedDestination = tags;

        window.TagFlags.Tags.Select(tag => tag.Name).ShouldBe(["beach", "Jane Doe"]);
    }

    public void Dispose() => host.Dispose();

    private MainWindowViewModel Create()
    {
        var localisation = LocalisationService.Load(typeof(MainWindowViewModel).Assembly, "en-GB");
        var tagFlags = new TagFlagEditorViewModel(store, localisation, NullLogger<TagFlagEditorViewModel>.Instance);

        return new MainWindowViewModel(
            host.Services.GetRequiredService<ScrapeViewModel>(),
            host.Services.GetRequiredService<SettingsViewModel>(),
            tagFlags,
            host.Services.GetRequiredService<CloudSyncViewModel>(),
            localisation,
            host.Services.GetRequiredService<UiPreferences>());
    }
}
