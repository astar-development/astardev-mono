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

    private static async Task<CanonicalItemState?> TargetedStateAsync(DatabaseTestHost host, SyncJobId job, ItemId itemId)
    {
        var read = await ItemNeighbourhood.ReadAsync(host.Services.GetRequiredService<IItemStateStore>(), host.Services.GetRequiredService<IKnownSnapshotStore>(), job, itemId, Token);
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
