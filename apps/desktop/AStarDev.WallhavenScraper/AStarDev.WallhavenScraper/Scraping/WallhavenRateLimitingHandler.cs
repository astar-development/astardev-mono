using System.Net;
using System.Threading.RateLimiting;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// Keeps Wallhaven calls within the site's limits: each <c>/api/</c> request first takes a permit from the shared limiter (image downloads do not),
/// and a <c>429 Too Many Requests</c> on any request is retried up to <see cref="MaximumRetries"/> times after its <c>Retry-After</c> delay.
/// Each attempt gets <see cref="AttemptTimeout"/> to its response headers; the limiter queue and the retry waits are not timed.
/// </summary>
/// <param name="limiter">The limiter every API request shares; see <see cref="CreateLimiter"/>.</param>
/// <param name="status">Shows the limiter wait and the retry delay on the Run page.</param>
/// <param name="timeProvider">Waits out the retry delay and times each attempt.</param>
/// <param name="logger">Records each back-off.</param>
internal sealed class WallhavenRateLimitingHandler(RateLimiter limiter, RateLimitStatus status, TimeProvider timeProvider, ILogger<WallhavenRateLimitingHandler> logger) : DelegatingHandler
{
    /// <summary>How often a 429 is retried before it is returned.</summary>
    public const int MaximumRetries = 3;

    /// <summary>The time one attempt may take to its response headers.</summary>
    public static readonly TimeSpan AttemptTimeout = TimeSpan.FromMinutes(1);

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
        var response = await SendAttemptAsync(request, cancellationToken);
        for (var retry = 1; retry <= MaximumRetries && response.StatusCode == HttpStatusCode.TooManyRequests; retry++)
        {
            var delay = RetryDelay(response);
            response.Dispose();
            ScrapeLog.RateLimited(logger, delay, retry);
            using (status.BackOff(timeProvider.GetUtcNow() + delay)) await Task.Delay(delay, timeProvider, cancellationToken);
            response = await SendAttemptAsync(request, cancellationToken);
        }

        return response;
    }

    private async Task<HttpResponseMessage> SendAttemptAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        using var lease = WallhavenApiKeyHandler.IsApiRequest(request) ? await AcquireAsync(cancellationToken) : null;
        using var timeout = new CancellationTokenSource(AttemptTimeout, timeProvider);
        using var attempt = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);

        return await base.SendAsync(request, attempt.Token);
    }

    private async Task<RateLimitLease> AcquireAsync(CancellationToken cancellationToken)
    {
        var lease = limiter.AttemptAcquire();
        if (lease.IsAcquired) return lease;

        lease.Dispose();
        using (status.Queue()) return await limiter.AcquireAsync(1, cancellationToken);
    }

    private TimeSpan RetryDelay(HttpResponseMessage response) => response.Headers.RetryAfter switch
    {
        { Delta: { } delta } => delta,
        { Date: { } date } => date > timeProvider.GetUtcNow() ? date - timeProvider.GetUtcNow() : TimeSpan.Zero,
        _ => DefaultRetryDelay
    };
}
