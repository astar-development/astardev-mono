using AStarDev.WallhavenScraper.Application;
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
}
