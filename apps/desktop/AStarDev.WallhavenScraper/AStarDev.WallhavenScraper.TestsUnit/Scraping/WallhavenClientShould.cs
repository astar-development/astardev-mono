using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class WallhavenClientShould
{
    [Fact]
    public async Task ExplainThatTheSearchMustUseTheApiWhenWallhavenSendsAWebPage()
    {
        using var http = new HttpClient(new FakeWallhaven(), disposeHandler: true);

        var page = await new WallhavenClient(http).GetPageAsync(new Uri($"{FakeWallhaven.BaseUrl}search?q=id:101&page=1"), new ApiKey("made-up-key"), TestContext.Current.CancellationToken);

        var reason = page.ShouldBeOfType<Fail<SearchPage, ScraperError>>().Error.Reason;
        reason.ShouldContain("text/html");
        reason.ShouldContain("/api/v1/search");
        reason.ShouldNotContain("invalid start of a value");
    }
}
