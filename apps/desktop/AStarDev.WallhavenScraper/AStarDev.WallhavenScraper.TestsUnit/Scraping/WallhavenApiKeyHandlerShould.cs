using System.Net;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class WallhavenApiKeyHandlerShould
{
    [Fact]
    public async Task SendTheKeyToApiPathsOnly()
    {
        var sentKeys = new Dictionary<string, string?>();
        using var invoker = new HttpMessageInvoker(new WallhavenApiKeyHandler
        {
            InnerHandler = new StubHandler(request =>
            {
                sentKeys[request.RequestUri!.AbsolutePath] = request.Headers.TryGetValues(WallhavenApiKeyHandler.HeaderName, out var values) ? values.Single() : null;

                return new HttpResponseMessage(HttpStatusCode.OK);
            })
        });

        foreach (var url in new[] { "https://wallhaven.example.test/api/v1/search?q=id:1", "https://images.example.test/full/abc123.jpg" })
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Options.Set(WallhavenApiKeyHandler.ApiKeyOption, new ApiKey("made-up-key"));
            request.Headers.Add(WallhavenApiKeyHandler.HeaderName, "made-up-stray-key");
            using var _ = await invoker.SendAsync(request, TestContext.Current.CancellationToken);
        }

        sentKeys["/api/v1/search"].ShouldBe("made-up-key");
        sentKeys["/full/abc123.jpg"].ShouldBeNull();
    }
}
