using AStarDev.WallhavenScraper.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// The Run page's rate-limit indicator: a badge while a request waits for a limiter permit, and a countdown in whole seconds to the retry of a request
/// backing off after a <c>429</c>, ticked every second from <see cref="TimeProvider"/>.
/// </summary>
internal sealed partial class RateLimitViewModel : ObservableObject
{
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    private readonly RateLimitStatus status;
    private readonly LocalisationService localisation;
    private readonly TimeProvider time;
    private readonly Action<Action> post;
    private ITimer? timer;
    private DateTimeOffset? ticking;

    /// <summary>Starts following <paramref name="status"/>.</summary>
    /// <param name="status">What the rate limit is doing.</param>
    /// <param name="localisation">The countdown text.</param>
    /// <param name="time">Ticks the countdown.</param>
    /// <param name="post">Runs an action on the UI thread.</param>
    public RateLimitViewModel(RateLimitStatus status, LocalisationService localisation, TimeProvider time, Action<Action> post)
    {
        this.status = status;
        this.localisation = localisation;
        this.time = time;
        this.post = post;
        status.Changed += (_, _) => post(Refresh);
        Refresh();
    }

    /// <summary>Whether a request is waiting for a limiter permit.</summary>
    [ObservableProperty]
    public partial bool IsQueued { get; private set; }

    /// <summary>The seconds left until the backing-off request is retried; empty when none is backing off.</summary>
    [ObservableProperty]
    public partial string RetryCountdown { get; private set; } = string.Empty;

    private void Refresh()
    {
        IsQueued = status.IsQueued;
        if (status.RetryAt is not { } retryAt)
        {
            StopTicking();
            RetryCountdown = string.Empty;
            return;
        }

        var seconds = Math.Max(0, (int)Math.Ceiling((retryAt - time.GetUtcNow()).TotalSeconds));
        RetryCountdown = localisation.Format(ScrapeText.RateLimitRetry, ("seconds", seconds));
        if (ticking == retryAt) return;

        // A new back-off restarts the ticks from when it began, so they stay in step with its retry time.
        StopTicking();
        ticking = retryAt;
        timer = time.CreateTimer(_ => post(Refresh), null, Tick, Tick);
    }

    private void StopTicking()
    {
        timer?.Dispose();
        timer = null;
        ticking = null;
    }
}
