using System.Data.Common;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class KnownSnapshotStoreShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 28, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task list_baselines_for_more_item_ids_than_sqlite_allows_parameters()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var wanted = await CommitAsync(host, job, "a.txt");
        ItemId[] itemIds = [.. Enumerable.Range(0, 40_000).Select(_ => new ItemId(Guid.NewGuid())), wanted.ItemId];

        var listed = await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, itemIds, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value.ShouldBe([wanted]);
    }

    [Fact]
    public async Task list_the_ids_of_the_job_baselines()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var first = await CommitAsync(host, job, "a.txt");
        var second = await CommitAsync(host, job, "b.txt");

        var listed = await host.Services.GetRequiredService<IKnownSnapshotStore>().ListIdsAsync(job, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<ItemId>, StoreError>>().Value.ShouldBe([first.ItemId, second.ItemId], ignoreOrder: true);
    }

    [Fact]
    public async Task list_no_ids_for_a_job_without_baselines()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        await CommitAsync(host, job, "a.txt");

        var listed = await host.Services.GetRequiredService<IKnownSnapshotStore>().ListIdsAsync(new SyncJobId(Guid.NewGuid()), Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<ItemId>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task honour_cancellation_when_listing_ids()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IKnownSnapshotStore>().ListIdsAsync(new SyncJobId(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task list_only_the_baselines_of_the_requested_items()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var wanted = await CommitAsync(host, job, "a.txt");
        await CommitAsync(host, job, "b.txt");

        var listed = await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, [wanted.ItemId, new ItemId(Guid.NewGuid())], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value.ShouldBe([wanted]);
    }

    [Fact]
    public async Task honour_cancellation_when_given_item_ids()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(new SyncJobId(Guid.NewGuid()), [new ItemId(Guid.NewGuid())], cancelled.Token));
    }

    [Fact]
    public async Task list_only_the_baselines_at_the_given_paths()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var wanted = await CommitAsync(host, job, "a.txt");
        await CommitAsync(host, job, "b.txt");

        var listed = await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAtPathsAsync(job, [new RelativePath("a.txt"), new RelativePath("c.txt")], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value.ShouldBe([wanted]);
    }

    [Fact]
    public async Task find_baselines_at_paths_through_the_job_and_path_index()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = KnownSnapshotStore.AtPaths(context, new SyncJobId(Guid.NewGuid()), [new RelativePath("a.txt")]).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldContain("SEARCH k USING INDEX IX_KnownSnapshots_SyncJobId_Path (SyncJobId=? AND Path=?)");
    }

    [Fact]
    public async Task list_the_baselines_of_a_job_through_the_job_and_path_index()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = KnownSnapshotStore.OfJob(context, new SyncJobId(Guid.NewGuid())).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldBe(["SEARCH k USING INDEX IX_KnownSnapshots_SyncJobId_Path (SyncJobId=?)"]);
    }

    [Fact]
    public async Task leave_out_requested_baselines_of_other_jobs()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var other = (await ItemStateStoreShould.AddOtherJobAsync(host)).Id;
        var wanted = await CommitAsync(host, job, "a.txt");
        var foreign = await CommitAsync(host, other, "b.txt");

        var listed = await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, [wanted.ItemId, foreign.ItemId], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value.ShouldBe([wanted]);
    }

    [Fact]
    public async Task find_requested_baselines_through_the_primary_key()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = KnownSnapshotStore.WithIds(context, [new ItemId(Guid.NewGuid())]).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldContain(detail => detail.StartsWith("SEARCH k USING INDEX sqlite_autoindex_KnownSnapshots_1 (ItemId=?)"));
        plan.ShouldNotContain(detail => detail.Contains("SyncJobId"));
    }

    [Fact]
    public async Task honour_cancellation_when_given_paths()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IKnownSnapshotStore>().ListAtPathsAsync(new SyncJobId(Guid.NewGuid()), [new RelativePath("a.txt")], cancelled.Token));
    }

    private static async Task<List<string>> QueryPlanAsync(DbCommand command)
    {
        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
            plan.Add(reader.GetString(3));

        return plan;
    }

    private static async Task<KnownEntry> CommitAsync(PersistenceTestHost host, SyncJobId job, string path)
    {
        var entry = new KnownEntry(new ItemId(Guid.NewGuid()), new KnownSnapshot(new RelativePath(path), 10, Stamp, null, null));
        var operation = new OperationId(Guid.NewGuid());
        var known = host.Services.GetRequiredService<IKnownSnapshotStore>();
        await known.StageAsync(job, operation, entry.ItemId, entry.Snapshot, Token);
        await known.CommitAsync(operation, Token);

        return entry;
    }
}
