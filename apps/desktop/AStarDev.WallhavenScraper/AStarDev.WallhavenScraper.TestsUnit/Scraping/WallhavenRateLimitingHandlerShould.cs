using System.Net;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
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
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, new RateLimitStatus(), time, NullLogger<WallhavenRateLimitingHandler>.Instance)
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

    [Fact]
    public async Task RetryAnImageDownloadAfterTheServerDelay()
    {
        var time = new FakeTimeProvider();
        var responses = new Queue<HttpResponseMessage>(
        [
            new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(5)) } },
            new HttpResponseMessage(HttpStatusCode.OK)
        ]);
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, new RateLimitStatus(), time, NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ => responses.Dequeue())
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://w.wallhaven.example.test/full/ab/wallhaven-ab12cd.jpg");

        var sending = invoker.SendAsync(request, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(5));
        using var response = await sending;

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        responses.ShouldBeEmpty();
    }

    [Fact]
    public async Task TimeOutAnAttemptThatTakesLongerThanTheAttemptTimeout()
    {
        var time = new FakeTimeProvider();
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, new RateLimitStatus(), time, NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new HangingHandler()
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");

        var sending = invoker.SendAsync(request, TestContext.Current.CancellationToken);
        time.Advance(WallhavenRateLimitingHandler.AttemptTimeout);

        _ = await Should.ThrowAsync<OperationCanceledException>(sending);
    }

    [Fact]
    public async Task NotCountARetryDelayAgainstTheAttemptTimeout()
    {
        var time = new FakeTimeProvider();
        var longWait = WallhavenRateLimitingHandler.AttemptTimeout * 10;
        var responses = new Queue<HttpResponseMessage>(
        [
            new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(longWait) } },
            new HttpResponseMessage(HttpStatusCode.OK)
        ]);
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, new RateLimitStatus(), time, NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ => responses.Dequeue())
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");

        var sending = invoker.SendAsync(request, TestContext.Current.CancellationToken);
        time.Advance(longWait);
        using var response = await sending;

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
    }

    [Fact]
    public async Task ReportTheRetryTimeWhileBackingOff()
    {
        var time = new FakeTimeProvider();
        var status = new RateLimitStatus();
        var responses = new Queue<HttpResponseMessage>(
        [
            new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)) } },
            new HttpResponseMessage(HttpStatusCode.OK)
        ]);
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, status, time, NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ => responses.Dequeue())
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");

        var sending = invoker.SendAsync(request, TestContext.Current.CancellationToken);
        status.RetryAt.ShouldBe(time.GetUtcNow() + TimeSpan.FromSeconds(30));
        time.Advance(TimeSpan.FromSeconds(30));
        using var response = await sending;

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        status.RetryAt.ShouldBeNull();
    }

    [Fact]
    public async Task ClearTheRetryTimeWhenTheBackOffIsCancelled()
    {
        var time = new FakeTimeProvider();
        var status = new RateLimitStatus();
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, status, time, NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.TooManyRequests) { Headers = { RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)) } })
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");
        using var cancellation = new CancellationTokenSource();

        var sending = invoker.SendAsync(request, cancellation.Token);
        await cancellation.CancelAsync();

        _ = await Should.ThrowAsync<OperationCanceledException>(sending);
        status.RetryAt.ShouldBeNull();
    }

    [Fact]
    public async Task ReportQueuedWhileWaitingForAPermit()
    {
        var status = new RateLimitStatus();
        using var limiter = new ConcurrencyLimiter(new ConcurrencyLimiterOptions { PermitLimit = 1, QueueLimit = 1 });
        var held = limiter.AttemptAcquire();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, status, new FakeTimeProvider(), NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");

        var sending = invoker.SendAsync(request, TestContext.Current.CancellationToken);
        status.IsQueued.ShouldBeTrue();
        held.Dispose();
        using var response = await sending;

        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        status.IsQueued.ShouldBeFalse();
    }

    [Fact]
    public async Task NotReportQueuedWhenAPermitIsFree()
    {
        var status = new RateLimitStatus();
        var queuedSeen = false;
        status.Changed += (_, _) => queuedSeen |= status.IsQueued;
        using var limiter = WallhavenRateLimitingHandler.CreateLimiter();
        using var invoker = new HttpMessageInvoker(new WallhavenRateLimitingHandler(limiter, status, new FakeTimeProvider(), NullLogger<WallhavenRateLimitingHandler>.Instance)
        {
            InnerHandler = new StubHandler(_ => new HttpResponseMessage(HttpStatusCode.OK))
        });
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://wallhaven.example.test/api/v1/search?q=id:1&page=1");

        using var response = await invoker.SendAsync(request, TestContext.Current.CancellationToken);

        queuedSeen.ShouldBeFalse();
    }

    private sealed class HangingHandler : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);

            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }
}
