using AStarDev.CloudSync.IPC;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.TestsUnit.Scraping;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.WallhavenScraper.TestsUnit.CloudSync;

public sealed class PendingTagsShould : ScrapeFixture
{
    private readonly FakeDaemon daemon = new();

    [Fact]
    public async Task QueueWhenTheDaemonIsUnreachable()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));
        daemon.Reachable = false;

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        Store.Pending.ShouldBe([new(path, "beach", "Nature")]);
        daemon.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendQueuedTagsOnceTheDaemonRecordsTheFile()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));

        await Sender().SendAsync(TestContext.Current.CancellationToken);
        Store.Pending.ShouldNotBeEmpty();
        _ = daemon.Recorded.Add(path);
        await Sender().SendAsync(TestContext.Current.CancellationToken);

        daemon.Sent.Count.ShouldBe(2);
        daemon.Sent.ShouldAllBe(sent => sent.Files.Single().Path == path);
        Store.Pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task DropEntriesWhoseFileIsGone()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));
        File.Delete(path);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        Store.Pending.ShouldBeEmpty();
        daemon.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task DropEntriesOutsideEverySyncScope()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));
        _ = daemon.Outside.Add(path);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        Store.Pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendEveryNonIgnoredTagWithItsCategory()
    {
        var path = await DownloadAsync("wall1", (1, "Jane Doe", "Models"), (2, "beach", "Nature"));
        _ = daemon.Recorded.Add(path);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        var file = daemon.Sent.ShouldHaveSingleItem().Files.ShouldHaveSingleItem();
        file.Path.ShouldBe(path);
        file.Tags.ShouldBe([new PathTag("Jane Doe", "Models"), new PathTag("beach", "Nature")], ignoreOrder: true);
    }

    [Fact]
    public void SplitFilesIntoBatchesWithinTheSizeLimit()
    {
        PathTags[] files = [.. Enumerable.Range(0, 5).Select(index => new PathTags($"/pictures/{index}.jpg", [new PathTag("beach", "Nature")]))];

        var batches = PendingTagSender.Batches(files, maxBytes: 150).ToList();

        batches.Count.ShouldBeGreaterThan(1);
        batches.SelectMany(batch => batch).ShouldBe(files);
    }

    private PendingTagSender Sender() => new(Store, () => daemon, NullLogger<PendingTagSender>.Instance);

    private async Task<string> DownloadAsync(string wallpaperId, params (long Id, string Name, string Category)[] tags)
    {
        _ = Wallhaven.WithTags(wallpaperId, tags);
        var outcome = await Ingestion().IngestPageAsync(new ScrapeTarget(Settings, PersonCategoryDefaults.Names, FamousPeopleDefaults.Names, "Test Category"), [new(wallpaperId, "image/jpeg", FakeWallhaven.ImageUrl(wallpaperId))], _ => { }, TestContext.Current.CancellationToken);
        outcome.Counts.Downloaded.ShouldBe(1);

        return SavedFiles.Single(file => file.Contains(wallpaperId, StringComparison.Ordinal));
    }
}
