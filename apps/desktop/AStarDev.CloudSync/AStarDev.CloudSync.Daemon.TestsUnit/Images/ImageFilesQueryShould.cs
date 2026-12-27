using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Images;

public sealed class ImageFilesQueryShould
{
    private const int FrameSize = 1024 * 1024;
    private const long Cursor = 7;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 12, 0, 0, TimeSpan.Zero);
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RefuseInRecoveryMode()
    {
        var store = new StubStore([]);

        var result = await Query(store, DatabaseMode.Recovery).HandleAsync(new ListImageFiles(), Token);

        result.ShouldBeOfType<Fail<ImageFilePage, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>();
        store.Criteria.ShouldBeNull();
    }

    [Fact]
    public async Task PassOnTheStoresFullResyncSignalAndChangeCursor()
    {
        var store = new StubStore([], fullResync: true);

        var page = await PageAsync(Query(store), new ListImageFiles(SinceChange: 3));

        (page.FullResyncRequired, page.ChangeCursor, page.NextAfterItemId).ShouldBe((true, Cursor, (Guid?)null));
        page.Files.ShouldBeEmpty();
    }

    [Fact]
    public async Task AddTheVideoExtensionsWhenVideosAreAskedFor()
    {
        var store = new StubStore([]);

        _ = await PageAsync(Query(store), new ListImageFiles(IncludeVideos: true));

        store.Criteria.ShouldNotBeNull().Extensions.ShouldBe([.. ImageExtensions.All, .. VideoExtensions.All]);
        store.Criteria.Extensions.ShouldContain("mp4");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LeaveOutOnlyTheVideosNotAskedForWhenOtherFilesAre(bool includeVideos)
    {
        var store = new StubStore([]);

        _ = await PageAsync(Query(store), new ListImageFiles(IncludeVideos: includeVideos, IncludeOtherFiles: true));

        var criteria = store.Criteria.ShouldNotBeNull();
        criteria.AllExcept.ShouldBeTrue();
        criteria.Extensions.ShouldBe(includeVideos ? [] : VideoExtensions.All);
    }

    [Fact]
    public async Task SayWhetherEachFileIsAnImageAVideoOrAnotherFile()
    {
        var store = new StubStore([File("a.JPG", isOnDisk: true), File("b.mp4", isOnDisk: true), File("c.pdf", isOnDisk: true), File("README", isOnDisk: true)]);

        var page = await PageAsync(Query(store), new ListImageFiles(IncludeVideos: true, IncludeOtherFiles: true));

        page.Files.Select(file => file.Kind).ShouldBe([FileKind.Image, FileKind.Video, FileKind.Other, FileKind.Other]);
    }

    [Fact]
    public async Task PassTheItemCursorTheChangeCursorTheImageExtensionsAndABoundedTakeToTheStore()
    {
        var store = new StubStore([]);
        var after = Guid.NewGuid();

        var page = await PageAsync(Query(store), new ListImageFiles(after, 42, 5000));
        var criteria = store.Criteria.ShouldNotBeNull();

        (criteria.After, criteria.SinceChange, criteria.Take).ShouldBe((Option.Some(new ItemId(after)), Option.Some(42L), 1000));
        criteria.Extensions.ShouldBe(ImageExtensions.All);
        criteria.Extensions.ShouldContain("heic");
        page.FullResyncRequired.ShouldBeFalse();

        await PageAsync(Query(store), new ListImageFiles(Take: 0));
        store.Criteria.ShouldNotBeNull().Take.ShouldBe(1);
        store.Criteria.SinceChange.ShouldBe(Option.None<long>());
    }

    [Fact]
    public async Task ReturnFilesAndRemovedItemsWithTheLastEntryAsTheNextCursorWhileMoreFollow()
    {
        var onDisk = File("Pictures/beach.jpg", isOnDisk: true);
        var remoteOnly = File("Pictures/sea.jpg", isOnDisk: false);
        var removed = new ImageFileEntry(new ItemId(Guid.NewGuid()), Option.None<ListedImageFile>());
        var store = new StubStore([onDisk, removed, remoteOnly], hasMore: true);

        var page = await PageAsync(Query(store), new ListImageFiles());

        page.Files.Select(file => file.LocalPath).ShouldBe([Path.Combine("/home/ada/OneDrive", "Pictures/beach.jpg"), null]);
        var file = page.Files[0];
        (file.ItemId, file.RelativePath, file.Size, file.LocalHash, file.AccountName).ShouldBe((onDisk.ItemId.Value, "Pictures/beach.jpg", 10L, "hash", "ada@example.com"));
        page.RemovedItemIds.ShouldBe([removed.ItemId.Value]);
        (page.NextAfterItemId, page.ChangeCursor).ShouldBe((remoteOnly.ItemId.Value, Cursor));
    }

    [Fact]
    public async Task EndTheListingWhenTheStoreHasNoMore()
    {
        var store = new StubStore([File("a.jpg", isOnDisk: true)]);

        (await PageAsync(Query(store), new ListImageFiles())).NextAfterItemId.ShouldBeNull();
    }

    [Fact]
    public async Task CutAPageThatWouldNotFitOneMessageAndContinueAfterTheLastEntryKept()
    {
        var entries = Enumerable.Range(0, 1000).Select(index => File($"{new string('é', 1000)}/{index}.jpg", isOnDisk: true)).ToList();
        var store = new StubStore(entries);

        var page = await PageAsync(Query(store), new ListImageFiles());

        page.Files.Count.ShouldBeInRange(1, 999);
        page.NextAfterItemId.ShouldBe(page.Files[^1].ItemId);
        JsonSerializer.SerializeToUtf8Bytes(page, Wire).Length.ShouldBeLessThan(FrameSize - 4096);
    }

    private static ImageFileEntry File(string path, bool isOnDisk)
        => new(new ItemId(Guid.NewGuid()), Option.Some(new ListedImageFile(new AccountId(Guid.NewGuid()), "ada@example.com", new RelativePath(path), "/home/ada/OneDrive", isOnDisk, 10,
            isOnDisk ? Option.Some("hash") : Option.None<string>(), Now, Now)));

    private static ImageFilesQuery Query(IImageFileStore store, DatabaseMode mode = DatabaseMode.Normal) => new(store, new StubDatabaseState(mode));

    private static async Task<ImageFilePage> PageAsync(ImageFilesQuery query, ListImageFiles request)
        => (await query.HandleAsync(request, Token)).ShouldBeOfType<Ok<ImageFilePage, IpcError>>().Value;

    private sealed class StubDatabaseState(DatabaseMode mode) : IDatabaseState
    {
        public DatabaseMode Mode => mode;

        public string? RecoveryReason => "corrupt";
    }

    private sealed class StubStore(IReadOnlyList<ImageFileEntry> entries, bool hasMore = false, bool fullResync = false) : IImageFileStore
    {
        public ImageFileCriteria? Criteria { get; private set; }

        public Task<Result<ImageFileListing, StoreError>> ListAsync(ImageFileCriteria criteria, CancellationToken cancellationToken)
        {
            Criteria = criteria;

            return Task.FromResult<Result<ImageFileListing, StoreError>>(new Ok<ImageFileListing, StoreError>(new ImageFileListing(entries, hasMore, Cursor, fullResync)));
        }
    }
}
