using System.Data.Common;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class ItemStateStoreShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_files_for_more_item_ids_than_sqlite_allows_parameters()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var wanted = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));
        ItemId[] itemIds = [.. Enumerable.Range(0, 40_000).Select(_ => new ItemId(Guid.NewGuid())), wanted];

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, itemIds, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Select(item => item.ItemId).ShouldBe([wanted]);
    }

    [Fact]
    public async Task list_a_file_seen_on_both_sides_with_each_side()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var item = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "Docs/a.txt", Local(3, "fp-local", "2049:1"), Remote(4, "fp-remote", "etag", "ctag"));

        var listed = await ListAsync(host, job.Id);

        listed.ShouldBe([new StoredItem(
            item,
            new RemoteItemId("remote-a"),
            new RelativePath("Docs/a.txt"),
            new LocalSnapshot(new RelativePath("Docs/a.txt"), 3, Stamp, new LocalIdentity("2049:1"), new ContentFingerprint("fp-local")),
            new RemoteSnapshot(new RemoteItemId("remote-a"), new RelativePath("Docs/a.txt"), 4, Stamp, new ETag("etag"), new CTag("ctag"), new ContentFingerprint("fp-remote")),
            new LocalIdentity("2049:1"),
            true)]);
    }

    [Fact]
    public async Task list_a_file_seen_only_locally_without_a_remote_side()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var item = await AddItemAsync(host, job.Id, ItemType.File, string.Empty, "a.txt", Local(3, null, null), null);

        var listed = await ListAsync(host, job.Id);

        listed.ShouldBe([new StoredItem(item, new RemoteItemId(string.Empty), new RelativePath("a.txt"), new LocalSnapshot(new RelativePath("a.txt"), 3, Stamp, null, null), null, null, true)]);
    }

    [Fact]
    public async Task list_a_file_seen_only_remotely_as_not_observed_locally()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var item = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));

        var listed = await ListAsync(host, job.Id);

        listed.ShouldBe([new StoredItem(item, new RemoteItemId("remote-a"), new RelativePath("a.txt"), null, new RemoteSnapshot(new RemoteItemId("remote-a"), new RelativePath("a.txt"), 4, Stamp, new ETag(string.Empty), null, null), null, false)]);
    }

    [Fact]
    public async Task list_a_locally_deleted_file_without_a_local_side_but_with_its_last_identity()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var item = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", Local(ILocalObservationStore.DeletedSize, null, "2049:1"), Remote(4, null, "etag", null));

        var listed = await ListAsync(host, job.Id);

        listed.ShouldBe([new StoredItem(item, new RemoteItemId("remote-a"), new RelativePath("a.txt"), null, new RemoteSnapshot(new RemoteItemId("remote-a"), new RelativePath("a.txt"), 4, Stamp, new ETag("etag"), null, null), new LocalIdentity("2049:1"), true)]);
    }

    [Fact]
    public async Task leave_out_folders_and_the_files_of_other_jobs()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var other = await AddOtherJobAsync(host);
        var file = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));
        await AddItemAsync(host, job.Id, ItemType.Folder, "remote-folder", "Docs", null, Remote(0, null, null, null));
        await AddItemAsync(host, other.Id, ItemType.File, "remote-b", "b.txt", null, Remote(4, null, null, null));

        var listed = await ListAsync(host, job.Id);

        listed.Select(item => item.ItemId).ShouldBe([file]);
    }

    [Fact]
    public async Task list_only_the_ids_of_the_job_files()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var other = await AddOtherJobAsync(host);
        var file = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));
        await AddItemAsync(host, job.Id, ItemType.Folder, "remote-folder", "Docs", null, Remote(0, null, null, null));
        await AddItemAsync(host, other.Id, ItemType.File, "remote-b", "b.txt", null, Remote(4, null, null, null));

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListIdsAsync(job.Id, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<ItemId>, StoreError>>().Value.ShouldBe([file]);
    }

    [Fact]
    public async Task honour_cancellation_when_listing_ids()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IItemStateStore>().ListIdsAsync(new SyncJobId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task list_only_the_requested_files_when_given_item_ids()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var wanted = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", Local(3, null, "2049:1"), Remote(4, null, "etag", null));
        await AddItemAsync(host, job.Id, ItemType.File, "remote-b", "b.txt", Local(3, null, null), Remote(4, null, null, null));

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, [wanted, new ItemId(Guid.NewGuid())], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ShouldBe([.. (await ListAsync(host, job.Id)).Where(item => item.ItemId == wanted)]);
    }

    [Fact]
    public async Task return_nothing_when_given_no_item_ids()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, [], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task list_only_the_files_at_the_given_paths()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var remote = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));
        var local = await AddItemAsync(host, job.Id, ItemType.File, string.Empty, "a.txt", Local(3, null, null), null);
        await AddItemAsync(host, job.Id, ItemType.File, "remote-b", "b.txt", null, Remote(4, null, null, null));
        await AddItemAsync(host, job.Id, ItemType.Folder, "remote-folder", "a.txt", null, Remote(0, null, null, null));

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListAtPathsAsync(job.Id, [new RelativePath("a.txt"), new RelativePath("c.txt")], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Select(item => item.ItemId).ShouldBe([remote, local], ignoreOrder: true);
    }

    [Fact]
    public async Task list_as_rename_candidates_only_known_files_gone_locally_and_new_local_only_files()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var deletedKnown = await AddKnownItemAsync(host, job.Id, "remote-a", "a.txt", Local(ILocalObservationStore.DeletedSize, null, "2049:1"), Remote(4, null, null, null));
        var unseenKnown = await AddKnownItemAsync(host, job.Id, "remote-b", "b.txt", null, Remote(4, null, null, null));
        await AddKnownItemAsync(host, job.Id, "remote-c", "c.txt", Local(4, null, null), Remote(4, null, null, null));
        var created = await AddItemAsync(host, job.Id, ItemType.File, string.Empty, "d.txt", Local(3, null, null), null);
        await AddKnownItemAsync(host, job.Id, string.Empty, "e.txt", Local(3, null, null), null);
        await AddItemAsync(host, job.Id, ItemType.File, "remote-f", "f.txt", null, Remote(4, null, null, null));
        await AddItemAsync(host, job.Id, ItemType.File, string.Empty, "g.txt", Local(ILocalObservationStore.DeletedSize, null, null), null);

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListRenameCandidatesAsync(job.Id, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Select(item => item.ItemId).ShouldBe([deletedKnown, unseenKnown, created], ignoreOrder: true);
    }

    [Theory]
    [InlineData(ILocalObservationStore.DeletedSize, true, true)]
    [InlineData(null, true, true)]
    [InlineData(4L, true, false)]
    [InlineData(ILocalObservationStore.DeletedSize, false, false)]
    public async Task report_a_file_missing_locally_only_when_it_has_a_baseline_and_no_copy_on_disk(long? localSize, bool known, bool expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var local = localSize is { } size ? Local(size, null, null) : null;
        if (known) await AddKnownItemAsync(host, job.Id, "remote-a", "a.txt", local, Remote(4, null, null, null));
        else await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", local, Remote(4, null, null, null));
        var other = await AddOtherJobAsync(host);
        await AddKnownItemAsync(host, other.Id, "remote-b", "b.txt", null, Remote(4, null, null, null));

        var missing = await host.Services.GetRequiredService<IItemStateStore>().HasLocallyMissingAsync(job.Id, Token);

        missing.ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBe(expected);
    }

    [Fact]
    public async Task honour_cancellation_when_looking_for_a_locally_missing_file()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IItemStateStore>().HasLocallyMissingAsync(new SyncJobId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task find_a_locally_missing_file_through_the_on_disk_index()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = ItemStateStore.LocallyMissing(context, new SyncJobId(Guid.NewGuid())).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldContain(detail => detail.Contains("USING INDEX IX_Items_SyncJobId_IsOnDisk (SyncJobId=? AND IsOnDisk=?)"));
        plan.ShouldNotContain(detail => detail.StartsWith("SCAN"));
    }

    [Fact]
    public async Task honour_cancellation_when_given_paths()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IItemStateStore>().ListAtPathsAsync(new SyncJobId(Guid.NewGuid()), [new RelativePath("a.txt")], cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_listing_rename_candidates()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IItemStateStore>().ListRenameCandidatesAsync(new SyncJobId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IItemStateStore>().ListAsync(new SyncJobId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_given_item_ids()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IItemStateStore>().ListAsync(new SyncJobId(Guid.NewGuid()), [new ItemId(Guid.NewGuid())], cancelled.Token));
    }

    [Fact]
    public async Task leave_out_requested_files_of_other_jobs()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var other = await AddOtherJobAsync(host);
        var wanted = await AddItemAsync(host, job.Id, ItemType.File, "remote-a", "a.txt", null, Remote(4, null, null, null));
        var foreign = await AddItemAsync(host, other.Id, ItemType.File, "remote-b", "b.txt", null, Remote(4, null, null, null));

        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, [wanted, foreign], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Select(item => item.ItemId).ShouldBe([wanted]);
    }

    [Fact]
    public async Task find_requested_files_and_their_snapshots_through_primary_keys()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = ItemStateStore.WithSnapshots(context, ItemStateStore.WithIds(context, [new ItemId(Guid.NewGuid())])).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldContain(detail => detail.StartsWith("SEARCH i USING INDEX sqlite_autoindex_Items_1 (Id=?)"));
        plan.Count(detail => detail.Contains("USING INDEX IX_ItemSnapshots_ItemId_SnapshotSource (ItemId=? AND SnapshotSource=?)")).ShouldBe(2);
        plan.ShouldNotContain(detail => detail.Contains("SyncJobId"));
    }

    [Fact]
    public async Task find_rename_candidates_through_the_on_disk_and_remote_id_indexes()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = ItemStateStore.WithSnapshots(context, ItemStateStore.RenameCandidates(context, new SyncJobId(Guid.NewGuid()))).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldContain(detail => detail.Contains("USING INDEX IX_Items_SyncJobId_IsOnDisk (SyncJobId=? AND IsOnDisk=?)"));
        plan.ShouldContain(detail => detail.Contains("USING INDEX IX_Items_SyncJobId_RemoteItemId (SyncJobId=? AND RemoteItemId=?)"));
        plan.ShouldNotContain(detail => detail.Contains("IX_Items_SyncJobId_LocalPath"));
        plan.ShouldNotContain(detail => detail.StartsWith("SCAN"));
    }

    private static async Task<List<string>> QueryPlanAsync(DbCommand command)
    {
        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
            plan.Add(reader.GetString(3));

        return plan;
    }

    internal static async Task<SyncJob> AddOtherJobAsync(PersistenceTestHost host)
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "bob@example.com", "acct-2", DateTimeOffset.UnixEpoch);
        await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token);
        var job = SyncJobStoreShould.NewJob(account.Id, BootstrapMode.Merge);
        await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token);

        return job;
    }

    private static async Task<IReadOnlyList<StoredItem>> ListAsync(PersistenceTestHost host, SyncJobId jobId)
        => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(jobId, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

    private static ItemSnapshotEntity Local(long size, string? hash, string? identity)
        => new() { Size = size, ModifiedUtc = Stamp, Hash = hash, LocalIdentity = identity, ObservedUtc = Stamp, SnapshotSource = SnapshotSource.Local };

    private static ItemSnapshotEntity Remote(long size, string? hash, string? etag, string? ctag)
        => new() { Size = size, ModifiedUtc = Stamp, Hash = hash, ETag = etag is null ? null : new ETag(etag), CTag = ctag, ObservedUtc = Stamp, SnapshotSource = SnapshotSource.Remote };

    private static async Task<ItemId> AddKnownItemAsync(PersistenceTestHost host, SyncJobId jobId, string remoteId, string path, ItemSnapshotEntity? local, ItemSnapshotEntity? remote)
    {
        var id = await AddItemAsync(host, jobId, ItemType.File, remoteId, path, local, remote);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        context.KnownSnapshots.Add(KnownSnapshotEntity.From(jobId, id, new KnownSnapshot(new RelativePath(path), 4, Stamp, null, null)));
        await context.SaveChangesAsync(Token);

        return id;
    }

    private static async Task<ItemId> AddItemAsync(PersistenceTestHost host, SyncJobId jobId, ItemType type, string remoteId, string path, ItemSnapshotEntity? local, ItemSnapshotEntity? remote)
    {
        var id = new ItemId(Guid.NewGuid());
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        context.Items.Add(new ItemEntity { Id = id, SyncJobId = jobId, ItemType = type, RemoteItemId = new RemoteItemId(remoteId), LocalPath = new RelativePath(path), IsOnDisk = local is not null && local.Size != ILocalObservationStore.DeletedSize, CreatedUtc = Stamp, UpdatedUtc = Stamp });
        foreach (var snapshot in new[] { local, remote }.OfType<ItemSnapshotEntity>())
        {
            snapshot.Id = new SnapshotId(Guid.NewGuid());
            snapshot.ItemId = id;
            context.ItemSnapshots.Add(snapshot);
        }

        await context.SaveChangesAsync(Token);

        return id;
    }
}
