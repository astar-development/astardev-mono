using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class ItemNeighbourhoodShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId Root = new("root");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task build_the_same_state_for_every_item_as_the_whole_job_does()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r-plain", "plain.txt", 5);
        await AddRemoteAsync(host, job, "r-moved", "new/moved.txt", 6);
        await AddRemoteAsync(host, job, "r-renamed", "old/renamed.txt", 10);
        await AddRemoteAsync(host, job, "r-ambiguous-1", "x/one.txt", 20);
        await AddRemoteAsync(host, job, "r-ambiguous-2", "x/two.txt", 20);
        await AddRemoteAsync(host, job, "r-deleted", "deleted.txt", 30);
        await AddRemoteAsync(host, job, "r-remote-only", "remote-only.txt", 7);
        var rows = await ItemsAsync(host, job);
        await CommitKnownAsync(host, job, IdOf(rows, "plain.txt"), "plain.txt", 5);
        await CommitKnownAsync(host, job, IdOf(rows, "new/moved.txt"), "old/moved.txt", 6);
        await CommitKnownAsync(host, job, IdOf(rows, "old/renamed.txt"), "old/renamed.txt", 10);
        await CommitKnownAsync(host, job, IdOf(rows, "x/one.txt"), "x/one.txt", 20);
        await CommitKnownAsync(host, job, IdOf(rows, "x/two.txt"), "x/two.txt", 20);
        await CommitKnownAsync(host, job, IdOf(rows, "deleted.txt"), "deleted.txt", 30);
        await CommitKnownAsync(host, job, new ItemId(Guid.NewGuid()), "orphan.txt", 8);
        await RecordLocalAsync(host, job, "plain.txt", 5);
        await RecordLocalAsync(host, job, "old/moved.txt", 6);
        await RecordLocalAsync(host, job, "new/renamed.txt", 10);
        await RecordLocalAsync(host, job, "y/ambiguous.txt", 20);
        await RecordLocalAsync(host, job, "deleted.txt", 30);
        await RecordDeletedAsync(host, job, "deleted.txt");
        await RecordLocalAsync(host, job, "moved-after-delete/deleted.txt", 30);
        await RecordLocalAsync(host, job, "orphan.txt", 8);
        await RecordLocalAsync(host, job, "new-local.txt", 9);
        var items = await ItemsAsync(host, job);
        var full = CanonicalStateBuilder.Build(items, await KnownAsync(host, job));
        var itemIds = items.Select(item => item.ItemId).Concat(full.Select(state => state.ItemId)).Distinct().ToList();

        var targeted = new List<CanonicalItemState?>();
        foreach (var itemId in itemIds)
            targeted.Add(await TargetedStateAsync(host, job, itemId));

        targeted.ShouldBe([.. itemIds.Select(itemId => full.FirstOrDefault(state => state.ItemId == itemId))]);
        full.Single(state => state.ItemId == IdOf(items, "old/renamed.txt")).Local.ShouldNotBeNull().Path.ShouldBe(new RelativePath("new/renamed.txt"));
        full.Single(state => state.ItemId == IdOf(items, "new/moved.txt")).Local.ShouldNotBeNull().Path.ShouldBe(new RelativePath("old/moved.txt"));
        full.Single(state => state.ItemId == IdOf(items, "x/one.txt")).Local.ShouldBeNull();
    }

    [Fact]
    public async Task build_the_same_state_for_every_item_while_nothing_is_gone_locally()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r-plain", "plain.txt", 5);
        await AddRemoteAsync(host, job, "r-remote-renamed", "new/moved.txt", 6);
        await AddRemoteAsync(host, job, "r-remote-only", "remote-only.txt", 7);
        var rows = await ItemsAsync(host, job);
        await CommitKnownAsync(host, job, IdOf(rows, "plain.txt"), "plain.txt", 5);
        await CommitKnownAsync(host, job, IdOf(rows, "new/moved.txt"), "old/moved.txt", 6);
        await CommitKnownAsync(host, job, new ItemId(Guid.NewGuid()), "orphan.txt", 8);
        await RecordLocalAsync(host, job, "plain.txt", 5);
        await RecordLocalAsync(host, job, "old/moved.txt", 6);
        await RecordLocalAsync(host, job, "orphan.txt", 8);
        await RecordLocalAsync(host, job, "new-local.txt", 9);
        await RecordLocalAsync(host, job, "another-new-local.txt", 5);
        var items = await ItemsAsync(host, job);
        var full = CanonicalStateBuilder.Build(items, await KnownAsync(host, job));
        var itemIds = items.Select(item => item.ItemId).Concat(full.Select(state => state.ItemId)).Distinct().ToList();

        var targeted = new List<CanonicalItemState?>();
        foreach (var itemId in itemIds)
            targeted.Add(await TargetedStateAsync(host, job, itemId));

        targeted.ShouldBe([.. itemIds.Select(itemId => full.FirstOrDefault(state => state.ItemId == itemId))]);
    }

    [Theory]
    [InlineData("remote-only.txt")]
    [InlineData("changed.txt")]
    public async Task read_no_rename_candidates_for_an_item_rename_detection_cannot_touch(string path)
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r-remote-only", "remote-only.txt", 7);
        await AddRemoteAsync(host, job, "r-changed", "changed.txt", 5);
        await AddRemoteAsync(host, job, "r-deleted", "deleted.txt", 30);
        var rows = await ItemsAsync(host, job);
        await CommitKnownAsync(host, job, IdOf(rows, "changed.txt"), "changed.txt", 5);
        await CommitKnownAsync(host, job, IdOf(rows, "deleted.txt"), "deleted.txt", 30);
        await RecordLocalAsync(host, job, "changed.txt", 6);
        await RecordDeletedAsync(host, job, "deleted.txt");
        await RecordLocalAsync(host, job, "new-local.txt", 9);
        var counted = new CountingItemStateStore(host.Services.GetRequiredService<IItemStateStore>());

        await ReadAsync(host, counted, job, IdOf(rows, path));

        counted.CandidateReads.ShouldBe(0);
    }

    [Fact]
    public async Task read_only_its_own_row_for_a_new_local_file_while_nothing_is_gone_locally()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        foreach (var index in Enumerable.Range(0, 20))
            await RecordLocalAsync(host, job, $"new-{index}.txt", index + 1);
        var items = await ItemsAsync(host, job);
        var counted = new CountingItemStateStore(host.Services.GetRequiredService<IItemStateStore>());

        var state = await ReadAsync(host, counted, job, items[0].ItemId);

        state.ShouldNotBeNull().Local.ShouldNotBeNull();
        counted.CandidateReads.ShouldBe(0);
        counted.ItemsRead.ShouldBe([items[0].ItemId]);
    }

    [Fact]
    public async Task see_a_new_local_file_become_a_rename_as_soon_as_the_old_file_is_gone()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r-old", "old.txt", 5);
        var known = IdOf(await ItemsAsync(host, job), "old.txt");
        await CommitKnownAsync(host, job, known, "old.txt", 5);
        await RecordLocalAsync(host, job, "old.txt", 5);
        await RecordLocalAsync(host, job, "new.txt", 5);
        var created = (await ItemsAsync(host, job)).Single(item => item.Path == new RelativePath("new.txt")).ItemId;
        var items = host.Services.GetRequiredService<IItemStateStore>();
        (await ReadAsync(host, items, job, created)).ShouldNotBeNull();

        await RecordDeletedAsync(host, job, "old.txt");

        (await ReadAsync(host, items, job, created)).ShouldBeNull();
        (await ReadAsync(host, items, job, known)).ShouldNotBeNull().Local.ShouldNotBeNull().Path.ShouldBe(new RelativePath("new.txt"));
    }

    [Fact]
    public async Task go_through_the_rename_candidates_once_however_many_pages_follow()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        foreach (var index in Enumerable.Range(0, 20))
            await RecordLocalAsync(host, job, $"new-{index}.txt", index + 1);
        await AddRemoteAsync(host, job, "r-plain", "plain.txt", 50);
        var rows = await ItemsAsync(host, job);
        var read = (await ItemNeighbourhood.ReadCandidatesAsync(Items(host), Baselines(host), job, Token)).ShouldBeOfType<Ok<ItemRows, StoreError>>().Value;
        var counted = new CountingRows(read.Items);
        var candidates = ItemNeighbourhood.Index(read with { Items = counted });
        await StatesAsync(host, candidates, job, [rows[0].ItemId]);
        var afterOnePage = counted.Reads;

        foreach (var row in rows)
            (await StatesAsync(host, candidates, job, [row.ItemId])).ShouldHaveSingleItem().ItemId.ShouldBe(row.ItemId);

        counted.Reads.ShouldBe(afterOnePage);
    }

    [Fact]
    public async Task pair_a_file_that_appeared_after_the_rename_candidates_were_read()
    {
        await using var host = DatabaseTestHost.Create();
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r-old", "old.txt", 5);
        var known = IdOf(await ItemsAsync(host, job), "old.txt");
        await CommitKnownAsync(host, job, known, "old.txt", 5);
        await RecordLocalAsync(host, job, "old.txt", 5);
        await RecordDeletedAsync(host, job, "old.txt");
        var candidates = ItemNeighbourhood.Index((await ItemNeighbourhood.ReadCandidatesAsync(Items(host), Baselines(host), job, Token)).ShouldBeOfType<Ok<ItemRows, StoreError>>().Value);
        await RecordLocalAsync(host, job, "new.txt", 5);
        var created = (await ItemsAsync(host, job)).Single(item => item.Path == new RelativePath("new.txt")).ItemId;

        var states = await StatesAsync(host, candidates, job, [known, created]);

        states.ShouldHaveSingleItem().Local.ShouldNotBeNull().Path.ShouldBe(new RelativePath("new.txt"));
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DatabaseTestHost.Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => ItemNeighbourhood.ReadAsync(host.Services.GetRequiredService<IItemStateStore>(), host.Services.GetRequiredService<IKnownSnapshotStore>(), new SyncJobId(Guid.NewGuid()), new ItemId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_reading_the_rename_candidates()
    {
        await using var host = DatabaseTestHost.Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => ItemNeighbourhood.ReadCandidatesAsync(host.Services.GetRequiredService<IItemStateStore>(), host.Services.GetRequiredService<IKnownSnapshotStore>(), new SyncJobId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_reading_several_items()
    {
        await using var host = DatabaseTestHost.Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => ItemNeighbourhood.ReadAsync(host.Services.GetRequiredService<IItemStateStore>(), host.Services.GetRequiredService<IKnownSnapshotStore>(), new SyncJobId(Guid.NewGuid()), new ItemRows([], []), [new ItemId(Guid.NewGuid())], cancelled.Token));
    }

    private static IItemStateStore Items(DatabaseTestHost host) => host.Services.GetRequiredService<IItemStateStore>();

    private static IKnownSnapshotStore Baselines(DatabaseTestHost host) => host.Services.GetRequiredService<IKnownSnapshotStore>();

    private static async Task<IReadOnlyList<CanonicalItemState>> StatesAsync(DatabaseTestHost host, ItemNeighbourhood.IndexedCandidates candidates, SyncJobId job, IReadOnlyCollection<ItemId> page)
        => (await candidates.StatesAsync(Items(host), Baselines(host), job, page, Token)).ShouldBeOfType<Ok<IReadOnlyList<CanonicalItemState>, StoreError>>().Value;

    private sealed class CountingRows(IReadOnlyList<StoredItem> inner) : IReadOnlyList<StoredItem>
    {
        public int Reads { get; private set; }

        public int Count => inner.Count;

        public StoredItem this[int index]
        {
            get
            {
                Reads++;

                return inner[index];
            }
        }

        public IEnumerator<StoredItem> GetEnumerator()
        {
            for (var index = 0; index < Count; index++) yield return this[index];
        }

        System.Collections.IEnumerator System.Collections.IEnumerable.GetEnumerator() => GetEnumerator();
    }

    private static async Task<CanonicalItemState?> TargetedStateAsync(DatabaseTestHost host, SyncJobId job, ItemId itemId)
    {
        var read = await ItemNeighbourhood.ReadAsync(host.Services.GetRequiredService<IItemStateStore>(), host.Services.GetRequiredService<IKnownSnapshotStore>(), job, itemId, Token);
        var rows = read.ShouldBeOfType<Ok<ItemRows, StoreError>>().Value;

        return CanonicalStateBuilder.Build(rows.Items, rows.Known).FirstOrDefault(state => state.ItemId == itemId);
    }

    private static async Task<CanonicalItemState?> ReadAsync(DatabaseTestHost host, IItemStateStore items, SyncJobId job, ItemId itemId)
    {
        var read = await ItemNeighbourhood.ReadAsync(items, host.Services.GetRequiredService<IKnownSnapshotStore>(), job, itemId, Token);
        var rows = read.ShouldBeOfType<Ok<ItemRows, StoreError>>().Value;

        return CanonicalStateBuilder.Build(rows.Items, rows.Known).FirstOrDefault(state => state.ItemId == itemId);
    }

    private static ItemId IdOf(IReadOnlyList<StoredItem> items, string path) => items.Single(item => item.Path == new RelativePath(path) && item.RemoteItemId.Value.Length > 0).ItemId;

    private static async Task<SyncJobId> SeedAsync(DatabaseTestHost host)
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", Stamp);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", Path.GetTempPath(), Root, BootstrapMode.Merge, true, Stamp, Stamp);
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, Root), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job.Id;
    }

    private static async Task AddRemoteAsync(DatabaseTestHost host, SyncJobId job, string id, string path, long size)
    {
        var item = new ProviderItem(new RemoteItemId(id), new RelativePath(path), ItemType.File, size, Stamp);
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, Root), [item], CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task RecordLocalAsync(DatabaseTestHost host, SyncJobId job, string path, long size)
    {
        var snapshot = new LocalSnapshot(new RelativePath(path), size, Stamp, null, new ContentFingerprint("fp" + size));
        (await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job, [snapshot], [], Stamp.AddHours(2), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task RecordDeletedAsync(DatabaseTestHost host, SyncJobId job, string path)
        => (await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job, [], [new RelativePath(path)], Stamp.AddHours(3), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

    private static async Task CommitKnownAsync(DatabaseTestHost host, SyncJobId job, ItemId item, string path, long size)
    {
        var store = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        (await store.StageAsync(job, operation, item, new KnownSnapshot(new RelativePath(path), size, Stamp, null, new ContentFingerprint("fp" + size)), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await store.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task<IReadOnlyList<StoredItem>> ItemsAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

    private static async Task<IReadOnlyList<KnownEntry>> KnownAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value;
}
