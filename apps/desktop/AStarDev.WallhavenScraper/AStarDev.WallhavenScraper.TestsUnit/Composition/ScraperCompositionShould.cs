using AStarDev.WallhavenScraper.Application;
using AStarDev.WallhavenScraper.Composition;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.WallhavenScraper.TestsUnit.Composition;

public sealed class ScraperCompositionShould
{
    [Fact]
    public void ResolveTheSettingsEditor()
    {
        using var host = App.CreateHost(Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db"));

        host.Services.GetRequiredService<SettingsViewModel>().ShouldNotBeNull();
    }

    [Fact]
    public void ResolveTheCategoriesScrape()
    {
        using var host = App.CreateHost(Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db"));

        host.Services.GetRequiredService<ScrapeViewModel>().ShouldNotBeNull();
    }

    [Fact]
    public void ResolveTheCloudSyncLink()
    {
        using var host = App.CreateHost(Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db"));

        host.Services.GetRequiredService<CloudSyncViewModel>().ShouldNotBeNull();
    }

    [Fact]
    public void LeaveTheWallhavenClientWithoutAWholeCallTimeout()
    {
        using var host = App.CreateHost(Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db"));

        host.Services.GetRequiredService<IHttpClientFactory>().CreateClient(nameof(WallhavenClient)).Timeout.ShouldBe(Timeout.InfiniteTimeSpan);
    }

    [Fact]
    public void ClaimItsOwnSingleInstanceLockUnderTheUsersRuntimeFolder()
    {
        using var host = App.CreateHost(Path.Combine(Path.GetTempPath(), $"wallhaven-scraper-{Guid.NewGuid():N}.db"));

        host.Services.GetRequiredService<AStarDev.SingleInstance.ISingleInstanceGuard>().ShouldNotBeNull();
        host.Services.GetRequiredService<AStarDev.SingleInstance.SingleInstanceOptions>().Name.ShouldBe("wallhaven-scraper");
        ScraperServiceCollectionExtensions.InstanceFolder("/run/user/1000").ShouldBe("/run/user/1000/astardev");
    }
}
