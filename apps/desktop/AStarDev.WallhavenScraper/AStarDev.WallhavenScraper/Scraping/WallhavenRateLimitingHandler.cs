using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// Keeps Wallhaven API calls within the API's limit: each <c>/api/</c> request first takes a permit from the shared limiter, and a
/// <c>429 Too Many Requests</c> is retried up to <see cref="MaximumRetries"/> times after its <c>Retry-After</c> delay. Image downloads are not limited.
/// </summary>
/// <param name="limiter">The limiter every API request shares; see <see cref="CreateLimiter"/>.</param>
/// <param name="timeProvider">Waits out the retry delay.</param>
/// <param name="logger">Records each back-off.</param>
internal sealed class WallhavenRateLimitingHandler(RateLimiter limiter, TimeProvider timeProvider, ILogger<WallhavenRateLimitingHandler> logger) : DelegatingHandler
{
    /// <summary>How often a 429 is retried before it is returned.</summary>
    public const int MaximumRetries = 3;

    /// <summary>The wait after a 429 without a usable <c>Retry-After</c>.</summary>
    public static readonly TimeSpan DefaultRetryDelay = TimeSpan.FromMinutes(1);

    /// <summary>The Wallhaven limit: at most 40 API requests in any minute; further requests queue.</summary>
    public static RateLimiter CreateLimiter() => new SlidingWindowRateLimiter(new SlidingWindowRateLimiterOptions
    {
        PermitLimit = 40,
        Window = TimeSpan.FromMinutes(1),
        SegmentsPerWindow = 12,
        QueueLimit = int.MaxValue,
        QueueProcessingOrder = QueueProcessingOrder.OldestFirst
    });

    /// <inheritdoc/>
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (!WallhavenApiKeyHandler.IsApiRequest(request)) return await base.SendAsync(request, cancellationToken);

        var response = await SendWithPermitAsync(request, cancellationToken);
        for (var retry = 1; retry <= MaximumRetries && response.StatusCode == HttpStatusCode.TooManyRequests; retry++)
        {
            var delay = RetryDelay(response);
            response.Dispose();
            ScrapeLog.RateLimited(logger, delay, retry);
            await Task.Delay(delay, timeProvider, cancellationToken);
            response = await SendWithPermitAsync(request, cancellationToken);
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendWithPermitAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var lease = await limiter.AcquireAsync(1, cancellationToken);

        return await base.SendAsync(request, cancellationToken);
    }

    private TimeSpan RetryDelay(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date > timeProvider.GetUtcNow() ? date - timeProvider.GetUtcNow() : TimeSpan.Zero,
        _ => DefaultRetryDelay
    };
}
