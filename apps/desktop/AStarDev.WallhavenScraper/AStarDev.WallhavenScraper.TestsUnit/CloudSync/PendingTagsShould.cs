using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Contracts;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.TestsUnit.Scraping;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.WallhavenScraper.TestsUnit.CloudSync;

public sealed class PendingTagsShould : ScrapeFixture
{
    private readonly FakePhotoManager photoManager = new();

    [Fact]
    public async Task QueueWhenThePhotoManagerIsClosed()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));
        photoManager.Reachable = false;

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        Store.Pending.ShouldBe([new(path, "beach", "Nature")]);
        photoManager.Sent.ShouldBeEmpty();
        photoManager.Disposals.ShouldBe(1);
    }

    [Theory]
    [InlineData(CommandOutcome.ValidationError, 2)]
    [InlineData(CommandOutcome.Rejected, 1)]
    public async Task KeepARefusedBatchAndTryTheNextOnlyWhenTheBatchItselfIsWrong(CommandOutcome refusal, int batchesSent)
    {
        // One tag fills a batch, so each file is sent alone.
        var first = await DownloadAsync("wall1", (1, new string('a', PendingTagSender.MaxBatchBytes), "Nature"));
        var second = await DownloadAsync("wall2", (2, "beach", "Nature"));
        photoManager.Indexed.UnionWith([first, second]);
        photoManager.Refusals.Enqueue(refusal);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        photoManager.Sent.Count.ShouldBe(batchesSent);
        Store.Pending.Select(tag => tag.LocalPath).ShouldBe(batchesSent == 2 ? [first] : [first, second]);
        photoManager.Disposals.ShouldBe(1);
    }

    [Fact]
    public async Task SendQueuedTagsOnceThePhotoManagerKnowsTheFile()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));

        await Sender().SendAsync(TestContext.Current.CancellationToken);
        Store.Pending.ShouldNotBeEmpty();
        _ = photoManager.Indexed.Add(path);
        await Sender().SendAsync(TestContext.Current.CancellationToken);

        photoManager.Sent.Count.ShouldBe(2);
        photoManager.Sent.ShouldAllBe(sent => sent.Files.Single().Path == path);
        Store.Pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task DropEntriesWhoseFileIsGone()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));
        File.Delete(path);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        Store.Pending.ShouldBeEmpty();
        photoManager.Sent.ShouldBeEmpty();
    }

    [Fact]
    public async Task DropEntriesOutsideEverySyncedFolder()
    {
        var path = await DownloadAsync("wall1", (1, "beach", "Nature"));
        _ = photoManager.Outside.Add(path);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        Store.Pending.ShouldBeEmpty();
    }

    [Fact]
    public async Task SendEveryNonIgnoredTagWithItsCategory()
    {
        var path = await DownloadAsync("wall1", (1, "Jane Doe", "Models"), (2, "beach", "Nature"));
        _ = photoManager.Indexed.Add(path);

        await Sender().SendAsync(TestContext.Current.CancellationToken);

        var file = photoManager.Sent.ShouldHaveSingleItem().Files.ShouldHaveSingleItem();
        file.Path.ShouldBe(path);
        file.Tags.ShouldBe([new TagName("Jane Doe", "Models"), new TagName("beach", "Nature")], ignoreOrder: true);
    }

    [Fact]
    public void SplitFilesIntoBatchesWithinTheSizeLimit()
    {
        FileToTag[] files = [.. Enumerable.Range(0, 5).Select(index => new FileToTag($"/pictures/{index}.jpg", [new TagName("beach", "Nature")]))];

        var batches = PendingTagSender.Batches(files, maxBytes: 150).ToList();

        batches.Count.ShouldBeGreaterThan(1);
        batches.SelectMany(batch => batch).ShouldBe(files);
    }

    private PendingTagSender Sender() => new(Store, () => photoManager, NullLogger<PendingTagSender>.Instance);

    private async Task<string> DownloadAsync(string wallpaperId, params (long Id, string Name, string Category)[] tags)
    {
        _ = Wallhaven.WithTags(wallpaperId, tags);
        var outcome = await Ingestion().IngestPageAsync(new ScrapeTarget(Settings, PersonCategoryDefaults.Names, FamousPeopleDefaults.Names, "Test Category"), [new(wallpaperId, "image/jpeg", FakeWallhaven.ImageUrl(wallpaperId))], _ => { }, TestContext.Current.CancellationToken);
        outcome.Counts.Downloaded.ShouldBe(1);

        return SavedFiles.Single(file => file.Contains(wallpaperId, StringComparison.Ordinal));
    }
}
