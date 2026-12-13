namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>
/// What the rate limit is doing to Wallhaven requests right now, written by <see cref="WallhavenRateLimitingHandler"/> and shown on the Run page.
/// <see cref="Changed"/> is raised on the thread that made the change.
/// </summary>
internal sealed class RateLimitStatus
{
    private readonly Lock gate = new();
    private int queued;
    private DateTimeOffset? retryAt;

    /// <summary>Raised after <see cref="IsQueued"/> or <see cref="RetryAt"/> changes.</summary>
    public event EventHandler? Changed;

    /// <summary>Whether a request is waiting for a permit from the app's limiter.</summary>
    public bool IsQueued
    {
        get
        {
            lock (gate) return queued > 0;
        }
    }

    /// <summary>When the request backing off after a <c>429</c> is sent again; <see langword="null"/> when none is backing off.</summary>
    public DateTimeOffset? RetryAt
    {
        get
        {
            lock (gate) return retryAt;
        }
    }

    /// <summary>Marks a request as waiting for a limiter permit until the result is disposed.</summary>
    /// <returns>Ends the wait.</returns>
    public IDisposable Queue()
    {
        Update(() => queued++);

        return new Ending(() => Update(() => queued--));
    }

    /// <summary>Marks a request as backing off until <paramref name="until"/>; disposing the result ends the back-off.</summary>
    /// <param name="until">When the request is sent again.</param>
    /// <returns>Ends the back-off.</returns>
    public IDisposable BackOff(DateTimeOffset until)
    {
        Update(() => retryAt = until);

        // A later back-off that replaced this one stays shown.
        return new Ending(() => Update(() => retryAt = retryAt == until ? null : retryAt));
    }

    private void Update(Action change)
    {
        lock (gate) change();
        Changed?.Invoke(this, EventArgs.Empty);
    }

    private sealed class Ending(Action end) : IDisposable
    {
        private int ended;

        public void Dispose()
        {
            if (Interlocked.Exchange(ref ended, 1) == 0) end();
        }
    }
}
