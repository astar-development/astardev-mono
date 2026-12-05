namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

/// <summary>The innermost handler of a test pipeline: answers each request with <paramref name="respond"/>, without the network.</summary>
internal sealed class StubHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
{
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) => Task.FromResult(respond(request));
}
