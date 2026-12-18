using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class ItemIndexStoreShould
{
    private const int Folders = 20;

    private static readonly DateTimeOffset Stamp = new(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task delete_many_items_of_a_page_in_a_bounded_number_of_commands()
    {
        var counter = new CommandCounter();
        await using var host = PersistenceTestHost.Create(configureServices: services => services.ConfigureDbContext<CloudSyncDbContext>(options => options.AddInterceptors(counter)));
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var scope = await AddScopeAsync(host);
        await AddItemsAsync(host, scope.SyncJobId, Folders);
        var changes = Enumerable.Range(0, Folders).SelectMany(index => new[] { Deleted($"folder{index}"), Deleted($"file{index}") }).Prepend(Modified("file0", "folder0/file0.txt")).ToList();
        counter.Reset();

        var applied = await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(scope, changes, null, Stamp, Token);

        var commands = counter.Commands;
        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        commands.ShouldBeLessThanOrEqualTo(5);
        (await RemainingAsync(host)).ShouldBe(["kept"]);
    }

    [Fact]
    public async Task forget_only_the_deleted_items_and_their_snapshots()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        await AddItemsAsync(host, scope.SyncJobId, 2);
        var changes = new List<ProviderChange> { Modified("file1", "folder1/file1.txt"), new(ChangeKind.Created, new RemoteItemId("fresh"), new ProviderItem(new RemoteItemId("fresh"), new RelativePath("fresh.txt"), ItemType.File, 1, Stamp)), Deleted("folder1"), Deleted("file1") };

        var applied = await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(scope, changes, null, Stamp, Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await RemainingAsync(host)).ShouldBe(["file0", "folder0", "fresh", "kept"]);
        (await SnapshotCountAsync(host)).ShouldBe(2);
    }

    [Fact]
    public async Task index_an_item_again_when_it_comes_back_after_it_was_deleted_in_the_same_page()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        await AddItemsAsync(host, scope.SyncJobId, 1);
        var changes = new List<ProviderChange> { Deleted("file0"), Modified("file0", "file0.txt") };

        var applied = await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(scope, changes, null, Stamp, Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await RemainingAsync(host)).ShouldBe(["file0", "folder0", "kept"]);
        (await SnapshotCountAsync(host)).ShouldBe(1);
    }

    [Fact]
    public async Task save_a_page_with_more_items_than_sqlite_allows_parameters_twice()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        var items = Enumerable.Range(0, 40_000).Select(index => new ProviderItem(new RemoteItemId($"remote-{index}"), new RelativePath($"f{index}.txt"), ItemType.File, index, Stamp)).ToList();

        var first = await store.SavePageAsync(scope, items, new CrawlCheckpoint(null, items.Count, true, null), Stamp, Token);
        var second = await store.SavePageAsync(scope, items, new CrawlCheckpoint(null, items.Count, true, null), Stamp.AddSeconds(1), Token);

        first.ShouldBeOfType<Ok<Unit, StoreError>>();
        second.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Fact]
    public async Task link_each_item_to_the_folder_graph_reports_as_its_parent_even_when_the_child_comes_first()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var items = new List<ProviderItem> { Reported("a", "Docs/a.txt", ItemType.File, "docs"), Reported("docs", "Docs", ItemType.Folder, "root"), Reported("loose", "loose.txt", ItemType.File) };

        var saved = await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, items, CrawlCheckpoint.None, Stamp, Token);

        saved.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await ParentsAsync(host)).ShouldBe(new Dictionary<string, string> { ["a"] = "docs", ["docs"] = "", ["loose"] = "" });
    }

    [Fact]
    public async Task link_a_row_stored_without_a_parent_when_a_later_enumeration_reports_its_parent()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        await AddItemsAsync(host, scope.SyncJobId, 1);

        var saved = await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, [Reported("file0", "folder0/file0.txt", ItemType.File, "folder0")], CrawlCheckpoint.None, Stamp, Token);

        saved.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await ParentsAsync(host))["file0"].ShouldBe("folder0");
    }

    [Fact]
    public async Task forget_every_linked_descendant_of_a_deleted_folder_and_their_snapshots()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        (await store.SavePageAsync(scope, Tree(), CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var applied = await store.ApplyDeltaPageAsync(scope, [Deleted("docs")], null, Stamp.AddHours(1), Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await RemainingAsync(host)).ShouldBe(["other"]);
        (await SnapshotCountAsync(host)).ShouldBe(1);
    }

    [Fact]
    public async Task keep_a_deleted_file_that_is_on_disk_as_a_local_only_row_and_remove_one_that_is_not()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        var observations = host.Services.GetRequiredService<ILocalObservationStore>();
        (await store.SavePageAsync(scope, Tree(), CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await observations.RecordAsync(scope.SyncJobId, [Seen("Docs/a.txt"), Seen("Docs/sub/b.txt")], [], Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await observations.RecordAsync(scope.SyncJobId, [], [new RelativePath("Docs/sub/b.txt")], Stamp.AddMinutes(1), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        var applied = await store.ApplyDeltaPageAsync(scope, [Deleted("docs")], null, Stamp.AddHours(1), Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        var kept = (await context.Items.AsNoTracking().ToListAsync(Token)).Where(row => row.RemoteItemId.Value != "other").ShouldHaveSingleItem();
        kept.LocalPath.ShouldBe(new RelativePath("Docs/a.txt"));
        kept.RemoteItemId.Value.ShouldBeEmpty();
        kept.ParentItemId.ShouldBeNull();
        kept.IsOnDisk.ShouldBeTrue();
        (await context.ItemSnapshots.AsNoTracking().Where(row => row.ItemId == kept.Id).Select(row => row.SnapshotSource).ToListAsync(Token)).ShouldBe([SnapshotSource.Local]);
    }

    [Fact]
    public async Task store_the_provider_content_hash_on_the_remote_snapshot()
    {
        await using var host = PersistenceTestHost.Create();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var scope = await AddScopeAsync(host);
        var hashed = Reported("a", "a.txt", ItemType.File) with { ContentHash = Option.Some("YRDDGAAAAAAAAAAAAwAAAAAAAAA=") };

        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, [hashed, Reported("b", "b.txt", ItemType.File)], CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        var hashes = await context.ItemSnapshots.Join(context.Items, snapshot => snapshot.ItemId, item => item.Id, (snapshot, item) => new { item.LocalPath, snapshot.Hash }).ToListAsync(Token);
        hashes.OrderBy(row => row.LocalPath.Value, StringComparer.Ordinal).Select(row => row.Hash).ShouldBe(["YRDDGAAAAAAAAAAAAwAAAAAAAAA=", null]);
    }

    private static LocalSnapshot Seen(string path) => new(new RelativePath(path), 1, Stamp, null, null);

    [Fact]
    public async Task keep_a_row_that_is_not_linked_to_the_deleted_folder_even_when_its_path_is_inside_it()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        await AddItemsAsync(host, scope.SyncJobId, 1);

        var applied = await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(scope, [Deleted("folder0")], null, Stamp, Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await RemainingAsync(host)).ShouldBe(["file0", "kept"]);
    }

    [Fact]
    public async Task keep_a_child_moved_out_of_a_folder_deleted_in_the_same_page()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        (await store.SavePageAsync(scope, Tree(), CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var moved = Reported("b", "Other/b.txt", ItemType.File, "other");

        var applied = await store.ApplyDeltaPageAsync(scope, [Deleted("docs"), new ProviderChange(ChangeKind.Modified, moved.RemoteItemId, moved)], null, Stamp.AddHours(1), Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await RemainingAsync(host)).ShouldBe(["b", "other"]);
        (await ParentsAsync(host))["b"].ShouldBe("other");
    }

    [Fact]
    public async Task link_a_child_listed_a_page_before_its_parent_once_the_enumeration_completes()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        await store.SavePageAsync(scope, [Reported("a", "docs/a.txt", ItemType.File, "docs"), Reported("lost", "gone/lost.txt", ItemType.File, "gone")], CrawlCheckpoint.None, Stamp, Token);

        var saved = await store.SavePageAsync(scope, [Reported("docs", "docs", ItemType.Folder)], new CrawlCheckpoint(null, 3, true, null), Stamp, Token);

        saved.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await ParentsAsync(host)).ShouldBe(new Dictionary<string, string> { ["a"] = "docs", ["docs"] = "", ["lost"] = "" });
        await store.ApplyDeltaPageAsync(scope, [Deleted("docs")], null, Stamp, Token);
        (await RemainingAsync(host)).ShouldBe(["lost"]);
    }

    [Fact]
    public async Task link_a_child_reported_a_delta_page_before_its_parent_once_the_last_page_arrives()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await AddScopeAsync(host);
        var store = host.Services.GetRequiredService<IItemIndexStore>();
        await store.ApplyDeltaPageAsync(scope, [new(ChangeKind.Created, new RemoteItemId("a"), Reported("a", "docs/a.txt", ItemType.File, "docs"))], null, Stamp, Token);

        var applied = await store.ApplyDeltaPageAsync(scope, [new(ChangeKind.Created, new RemoteItemId("docs"), Reported("docs", "docs", ItemType.Folder))], new DeltaToken("next"), Stamp, Token);

        applied.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await ParentsAsync(host))["a"].ShouldBe("docs");
    }

    private static ProviderChange Modified(string remoteId, string path) => new(ChangeKind.Modified, new RemoteItemId(remoteId), new ProviderItem(new RemoteItemId(remoteId), new RelativePath(path), ItemType.File, 99, Stamp));

    private static ProviderItem Reported(string remoteId, string path, ItemType type) => new(new RemoteItemId(remoteId), new RelativePath(path), type, 1, Stamp);

    private static ProviderItem Reported(string remoteId, string path, ItemType type, string parent) => Reported(remoteId, path, type) with { ParentRemoteItemId = Option.Some(new RemoteItemId(parent)) };

    private static List<ProviderItem> Tree()
        => [Reported("docs", "Docs", ItemType.Folder, "root"), Reported("a", "Docs/a.txt", ItemType.File, "docs"), Reported("sub", "Docs/sub", ItemType.Folder, "docs"), Reported("b", "Docs/sub/b.txt", ItemType.File, "sub"), Reported("other", "Other", ItemType.Folder, "root")];

    private static async Task<Dictionary<string, string>> ParentsAsync(PersistenceTestHost host)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        var rows = await context.Items.AsNoTracking().ToListAsync(Token);
        var remoteIds = rows.ToDictionary(row => row.Id, row => row.RemoteItemId.Value);

        return rows.OrderBy(row => row.RemoteItemId.Value, StringComparer.Ordinal).ToDictionary(row => row.RemoteItemId.Value, row => row.ParentItemId is { } parent ? remoteIds[parent] : "");
    }

    private static ProviderChange Deleted(string remoteId) => new(ChangeKind.Deleted, new RemoteItemId(remoteId));

    private static async Task<SyncScope> AddScopeAsync(PersistenceTestHost host)
    {
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var scope = new SyncScope(job.Id, new RemoteItemId("root"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);

        return scope;
    }

    private static async Task AddItemsAsync(PersistenceTestHost host, SyncJobId jobId, int folders)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        context.Items.Add(Item(jobId, ItemType.File, "kept", "kept.txt"));
        foreach (var index in Enumerable.Range(0, folders))
        {
            var folder = Item(jobId, ItemType.Folder, $"folder{index}", $"folder{index}");
            var file = Item(jobId, ItemType.File, $"file{index}", $"folder{index}/file{index}.txt");
            context.Items.AddRange(folder, file);
            context.ItemSnapshots.Add(new ItemSnapshotEntity { Id = new SnapshotId(Guid.NewGuid()), ItemId = file.Id, SnapshotSource = SnapshotSource.Remote, Size = 10, ModifiedUtc = Stamp, ObservedUtc = Stamp });
        }

        await context.SaveChangesAsync(Token);
    }

    private static ItemEntity Item(SyncJobId jobId, ItemType type, string remoteId, string path)
        => new() { Id = new ItemId(Guid.NewGuid()), SyncJobId = jobId, ItemType = type, RemoteItemId = new RemoteItemId(remoteId), LocalPath = new RelativePath(path), CreatedUtc = Stamp, UpdatedUtc = Stamp };

    private static async Task<List<string>> RemainingAsync(PersistenceTestHost host)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

        return [.. (await context.Items.Select(item => item.RemoteItemId).ToListAsync(Token)).Select(id => id.Value).Order(StringComparer.Ordinal)];
    }

    private static async Task<int> SnapshotCountAsync(PersistenceTestHost host)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

        return await context.ItemSnapshots.CountAsync(Token);
    }
}
