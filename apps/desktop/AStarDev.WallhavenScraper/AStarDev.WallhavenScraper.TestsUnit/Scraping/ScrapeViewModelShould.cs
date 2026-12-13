using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using Avalonia.Media;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class ScrapeViewModelShould : ScrapeFixture
{
    private readonly IThumbnailLoader thumbnails = Substitute.For<IThumbnailLoader>();
    private ScraperConfiguration saved = null!;

    [Fact]
    public async Task RunTheTickedModesEvenWhenTheyAreNotSaved()
    {
        _ = Wallhaven.WithPage(1, total: 0, lastPage: 1);
        var (scrape, settings) = await CreateAsync(Settings with { RunHot = false, RunTop = true, RunCategories = false });

        settings.RunTop = false;
        settings.RunHot = true;
        await scrape.RunCommand.ExecuteAsync(null);

        Wallhaven.Requests.Select(uri => uri.Query).ShouldAllBe(query => query.Contains("sorting=hot"));
        Wallhaven.Requests.ShouldNotBeEmpty();
        settings.RunHot.ShouldBeTrue();
        settings.RunTop.ShouldBeFalse();
    }

    [Fact]
    public async Task SaveTheModesTurnedOnByThePills()
    {
        _ = Wallhaven.WithPage(1, total: 0, lastPage: 1);
        var (scrape, settings) = await CreateAsync(Settings with { RunHot = false, RunTop = true, RunCategories = false });

        // The Run page's Hot, Top and Categories pills are bound to these values.
        settings.RunHot = true;
        settings.RunTop = false;
        settings.RunCategories = true;
        await scrape.RunCommand.ExecuteAsync(null);

        saved.Settings.RunHot.ShouldBeTrue();
        saved.Settings.RunTop.ShouldBeFalse();
        saved.Settings.RunCategories.ShouldBeTrue();
    }

    [Fact]
    public async Task NotMentionErrorsWhenNoSearchFailed()
    {
        _ = Wallhaven.WithPage(1, total: 0, lastPage: 1);
        var (scrape, _) = await CreateAsync(HotOnly);

        await scrape.RunCommand.ExecuteAsync(null);

        scrape.Status.ShouldBe("Finished: 0 downloaded.");
    }

    [Fact]
    public async Task CountTheSearchesThatStoppedOnAnError()
    {
        var (scrape, _) = await CreateAsync(HotOnly);

        await scrape.RunCommand.ExecuteAsync(null);

        scrape.Status.ShouldBe("Finished: 0 downloaded, 1 searches stopped on an error.");
    }

    [Fact]
    public async Task ShowTheLatestDownloadAsTheThumbnailAndDisposeTheOneItReplaces()
    {
        var (first, second) = (Image(), Image());
        WithHotWallpapers("aaa111", "bbb222");
        _ = thumbnails.LoadAsync(Arg.Is<string>(path => path.EndsWith("aaa111.jpg")), Arg.Any<CancellationToken>()).Returns(first);
        _ = thumbnails.LoadAsync(Arg.Is<string>(path => path.EndsWith("bbb222.jpg")), Arg.Any<CancellationToken>()).Returns(second);
        var (scrape, _) = await CreateAsync(HotOnly);

        await scrape.RunCommand.ExecuteAsync(null);

        scrape.Thumbnail.ShouldBeSameAs(second);
        scrape.ThumbnailName.ShouldBe("bbb222.jpg");
        ((IDisposable)first).Received(1).Dispose();
        ((IDisposable)second).DidNotReceive().Dispose();
    }

    [Fact]
    public async Task KeepThePreviousThumbnailWhenAFileCannotBeDecoded()
    {
        var first = Image();
        WithHotWallpapers("aaa111", "bbb222");
        _ = thumbnails.LoadAsync(Arg.Is<string>(path => path.EndsWith("aaa111.jpg")), Arg.Any<CancellationToken>()).Returns(first);
        _ = thumbnails.LoadAsync(Arg.Is<string>(path => path.EndsWith("bbb222.jpg")), Arg.Any<CancellationToken>()).Returns((IImage?)null);
        var (scrape, _) = await CreateAsync(HotOnly);

        await scrape.RunCommand.ExecuteAsync(null);

        scrape.Thumbnail.ShouldBeSameAs(first);
        scrape.ThumbnailName.ShouldBe("aaa111.jpg");
        SavedFiles.Count().ShouldBe(2);
    }

    [Fact]
    public async Task ClearTheThumbnailWhenANewRunStarts()
    {
        var first = Image();
        WithHotWallpapers("aaa111");
        _ = thumbnails.LoadAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(first);
        var (scrape, _) = await CreateAsync(HotOnly);
        await scrape.RunCommand.ExecuteAsync(null);

        // The second run finds only the known wallpaper, so it downloads nothing and shows nothing.
        await scrape.RunCommand.ExecuteAsync(null);

        scrape.Thumbnail.ShouldBeNull();
        scrape.ThumbnailName.ShouldBeNull();
        ((IDisposable)first).Received(1).Dispose();
    }

    [Fact]
    public async Task CountDownToTheRetryThenHide()
    {
        var status = new RateLimitStatus();
        var (scrape, _) = await CreateAsync(HotOnly, status);

        var backOff = status.BackOff(Time.GetUtcNow() + TimeSpan.FromSeconds(30));
        scrape.RateLimit.RetryCountdown.ShouldBe("Rate limited: retrying in 30 s.");
        Time.Advance(TimeSpan.FromSeconds(1));
        scrape.RateLimit.RetryCountdown.ShouldBe("Rate limited: retrying in 29 s.");
        Time.Advance(TimeSpan.FromSeconds(29));
        scrape.RateLimit.RetryCountdown.ShouldBe("Rate limited: retrying in 0 s.");
        backOff.Dispose();

        scrape.RateLimit.RetryCountdown.ShouldBeEmpty();
    }

    [Fact]
    public async Task ShowTheQueuedBadgeUntilThePermitIsGranted()
    {
        var status = new RateLimitStatus();
        var (scrape, _) = await CreateAsync(HotOnly, status);

        var queued = status.Queue();
        scrape.RateLimit.IsQueued.ShouldBeTrue();
        queued.Dispose();

        scrape.RateLimit.IsQueued.ShouldBeFalse();
    }

    [Fact]
    public async Task ResetTheCountersWhenARunStarts()
    {
        WithHotWallpapers("aaa111");
        var (scrape, _) = await CreateAsync(HotOnly);
        await scrape.RunCommand.ExecuteAsync(null);
        scrape.Counts.ShouldBe(new ScrapeCounts(Downloaded: 1));

        await scrape.RunCommand.ExecuteAsync(null);

        scrape.Counts.ShouldBe(new ScrapeCounts(Skipped: 1));
    }

    private ScraperSettings HotOnly => Settings with { RunHot = true, RunTop = false, RunCategories = false };

    private static IImage Image() => Substitute.For<IImage, IDisposable>();

    private void WithHotWallpapers(params string[] ids)
    {
        _ = Wallhaven.WithPage(1, total: ids.Length, lastPage: 1, ids);
        foreach (var id in ids) _ = Wallhaven.WithTags(id, (1, "beach", "Nature"));
    }

    private async Task<(ScrapeViewModel Scrape, SettingsViewModel Settings)> CreateAsync(ScraperSettings scraperSettings, RateLimitStatus? rateLimitStatus = null)
    {
        saved = new ScraperConfiguration(scraperSettings, [], PersonCategoryDefaults.Names, FamousPeopleDefaults.Names);
        var store = Substitute.For<IScraperStore>();
        store.LoadAsync(Arg.Any<CancellationToken>()).Returns(_ => new Ok<ScraperConfiguration, ScraperError>(saved));
        store.SaveAsync(Arg.Any<ScraperConfiguration>(), Arg.Any<CancellationToken>()).Returns(call =>
        {
            saved = call.Arg<ScraperConfiguration>();

            return new Ok<Unit, ScraperError>(Unit.Instance);
        });
        var localisation = LocalisationService.Load(typeof(ScrapeViewModel).Assembly, "en-GB");
        var settings = new SettingsViewModel(store, localisation, NullLogger<SettingsViewModel>.Instance);
        await settings.LoadAsync(TestContext.Current.CancellationToken);

        var rateLimit = new RateLimitViewModel(rateLimitStatus ?? new RateLimitStatus(), localisation, Time, action => action());

        return (new ScrapeViewModel(store, SearchOrchestrator(), settings, localisation, thumbnails, rateLimit, NullLogger<ScrapeViewModel>.Instance), settings);
    }
}
