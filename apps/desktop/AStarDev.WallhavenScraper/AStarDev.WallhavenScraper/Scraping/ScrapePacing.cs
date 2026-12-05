using System.Diagnostics.CodeAnalysis;

namespace AStarDev.WallhavenScraper.Scraping;

/// <summary>The random pause between pages and between downloads, so the scraper does not hammer Wallhaven.</summary>
/// <param name="Minimum">The shortest pause.</param>
/// <param name="Maximum">The longest pause.</param>
internal sealed record ScrapePacing(TimeSpan Minimum, TimeSpan Maximum)
{
    /// <summary>The old scraper's pause: two to three seconds.</summary>
    public static ScrapePacing Default { get; } = new(TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(3));

    /// <summary>No pause, for tests.</summary>
    public static ScrapePacing None { get; } = new(TimeSpan.Zero, TimeSpan.Zero);

    /// <summary>Waits a random time between <see cref="Minimum"/> and <see cref="Maximum"/>.</summary>
    [SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The value only spreads requests out.")]
    public Task WaitAsync(CancellationToken cancellationToken) => Task.Delay(Minimum + ((Maximum - Minimum) * Random.Shared.NextDouble()), cancellationToken);
}
