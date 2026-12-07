using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.WallhavenScraper.TestsUnit.Scraping;

/// <summary>A scrape wired to <see cref="FakeWallhaven"/>, <see cref="InMemoryScrapeStore"/>, no pauses and a temporary save folder that is deleted afterwards.</summary>
public abstract class ScrapeFixture : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), $"wallhaven-scrape-{Guid.NewGuid():N}");

    internal FakeWallhaven Wallhaven { get; } = new();

    internal InMemoryScrapeStore Store { get; } = new();

    /// <summary>The clock; local time is UTC, so <see cref="Today"/> is its date.</summary>
    internal FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 7, 9, 0, 0, TimeSpan.Zero));

    internal DateOnly Today => DateOnly.FromDateTime(Time.GetLocalNow().DateTime);

    internal ScraperSettings Settings => ScraperConfiguration.Empty.Settings with
    {
        BaseUrl = FakeWallhaven.BaseUrl,
        SearchStringPrefix = "api/v1/search?q=id:",
        SearchStringSuffix = "&categories=001&page=",
        TopWallpapers = "api/v1/search?categories=001&sorting=toplist&topRange=1Y&page=",
        BaseDirectory = Path.Combine(root, "base"),
        BaseDirectoryFamous = Path.Combine(root, "famous"),
        ApiKey = new ApiKey("made-up-key")
    };

    internal IEnumerable<string> SavedFiles => Directory.Exists(root) ? Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories) : [];

    internal WallpaperIngestion Ingestion() => new(Client(), Store, ScrapePacing.None, NullLogger<WallpaperIngestion>.Instance);

    internal CategoryScrape CategoryScrape() => new(Client(), Ingestion(), Store, ScrapePacing.None, Time, NullLogger<CategoryScrape>.Instance);

    internal HotAndTopScrape HotAndTopScrape() => new(Client(), Ingestion(), ScrapePacing.None, NullLogger<HotAndTopScrape>.Instance);

    internal SearchOrchestrator SearchOrchestrator() => new(HotAndTopScrape(), CategoryScrape());

    public void Dispose()
    {
        if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
    }

    private WallhavenClient Client() => new(new HttpClient(Wallhaven, disposeHandler: false));
}
