using System.Net;
using System.Net.Http.Headers;
using AStarDev.WallhavenScraper.Scraping;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

public sealed class WallhavenRateLimitingHandlerShould
{
    [Fact]
    public async Task RetryAfterTheServerDelay()
    {
        var time = new FakeTimeProvider();
        var sentAt = new List<DateTimeOffset>();
        var responses = new Queue<HttpResponseMessage>(
        [
            new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(5)) } },
            new HttpResponseMessage(HttpStatusCode.OK)
        ]);
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, time, NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ =>
            {
                sentAt.Add(time.GetUtcNow());

                return responses.Dequeue();
            })
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");

        var sending = invoker.SendAsync(request, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(4));
        sentAt.Count.ShouldBe(1);
        time.Advance(TimeSpan.FromSeconds(1));
        using var response = await sending;

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        sentAt.Count.ShouldBe(2);
        (sentAt[1] - sentAt[0]).ShouldBe(TimeSpan.FromSeconds(5));
    }
}
