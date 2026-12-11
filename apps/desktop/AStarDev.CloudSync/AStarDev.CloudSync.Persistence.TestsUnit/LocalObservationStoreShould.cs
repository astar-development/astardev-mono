using System.Data.Common;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class LocalObservationStoreShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);

    private static readonly string[] Paths = ["doc", "docs", "docs!x", "docs-old/y", "docs.txt", "docs/a.txt", "docs/sub", "docs/sub/b.txt", "docs/sub2/c.txt", "docs0", "docs2/x", "docs\u00e9/z", "other/docs/z"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task record_more_files_than_sqlite_allows_parameters_twice()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var present = Enumerable.Range(0, 40_000).Select(index => new LocalSnapshot(new RelativePath($"f{index}.txt"), index, Stamp, null, null)).ToList();

        var first = await store.RecordAsync(job.Id, present, [], Stamp, Token);
        var second = await store.RecordAsync(job.Id, present, [], Stamp.AddSeconds(1), Token);

        first.ShouldBeOfType<Ok<Unit, StoreError>>();
        second.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Fact]
    public async Task move_the_items_updated_time_whenever_its_local_hash_changes()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var path = new RelativePath("a.jpg");
        await store.RecordAsync(job.Id, [new LocalSnapshot(path, 3, Stamp, null, null)], [], Stamp, Token);
        await store.RecordAsync(job.Id, [new LocalSnapshot(path, 3, Stamp, null, new ContentFingerprint("first"))], [], Stamp.AddSeconds(1), Token);
        await store.RecordAsync(job.Id, [new LocalSnapshot(path, 3, Stamp, null, new ContentFingerprint("second"))], [], Stamp.AddSeconds(2), Token);

        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        (await context.Items.SingleAsync(Token)).UpdatedUtc.ShouldBe(Stamp.AddSeconds(2));
    }

    [Fact]
    public async Task round_trip_the_local_identity()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var snapshot = new LocalSnapshot(new RelativePath("a.txt"), 3, Stamp, new LocalIdentity("2049:1234"), new ContentFingerprint("fp"));

        await store.RecordAsync(job.Id, [snapshot], [], Stamp, Token);
        var listed = await store.ListPresentAsync(job.Id, [default], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<LocalSnapshot>, StoreError>>().Value.ShouldBe([snapshot]);
    }

    [Fact]
    public async Task list_only_the_latest_snapshot_of_each_file_seen_several_times()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var changed = new LocalSnapshot(new RelativePath("a.txt"), 5, Stamp.AddSeconds(1), null, new ContentFingerprint("a2"));
        var recreated = new LocalSnapshot(new RelativePath("c.txt"), 7, Stamp.AddSeconds(2), null, null);
        await store.RecordAsync(job.Id, [new LocalSnapshot(new RelativePath("a.txt"), 3, Stamp, null, new ContentFingerprint("a1")), new LocalSnapshot(new RelativePath("b.txt"), 4, Stamp, null, null), new LocalSnapshot(new RelativePath("c.txt"), 6, Stamp, null, null)], [], Stamp, Token);
        await store.RecordAsync(job.Id, [changed], [new RelativePath("b.txt"), new RelativePath("c.txt")], Stamp.AddSeconds(1), Token);
        await store.RecordAsync(job.Id, [recreated], [], Stamp.AddSeconds(2), Token);

        var listed = await store.ListPresentAsync(job.Id, [default], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<LocalSnapshot>, StoreError>>().Value.OrderBy(snapshot => snapshot.Path.Value).ShouldBe([changed, recreated]);
    }

    [Fact]
    public async Task keep_the_identity_of_a_deleted_file_for_rename_detection()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var snapshot = new LocalSnapshot(new RelativePath("a.txt"), 3, Stamp, new LocalIdentity("2049:1234"), null);
        await store.RecordAsync(job.Id, [snapshot], [], Stamp, Token);
        await store.RecordAsync(job.Id, [], [snapshot.Path], Stamp.AddSeconds(1), Token);

        var items = await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token);

        var row = items.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ShouldHaveSingleItem();
        row.Local.ShouldBeNull();
        row.LastLocalIdentity.ShouldBe(new LocalIdentity("2049:1234"));
    }

    [Theory]
    [InlineData("", new[] { "doc", "docs", "docs!x", "docs-old/y", "docs.txt", "docs/a.txt", "docs/sub", "docs/sub/b.txt", "docs/sub2/c.txt", "docs0", "docs2/x", "docs\u00e9/z", "other/docs/z" })]
    [InlineData("docs", new[] { "docs", "docs/a.txt", "docs/sub", "docs/sub/b.txt", "docs/sub2/c.txt" })]
    [InlineData("docs/sub", new[] { "docs/sub", "docs/sub/b.txt" })]
    [InlineData("doc", new[] { "doc" })]
    [InlineData("missing", new string[0])]
    public async Task list_only_the_subtree_folder_and_the_paths_under_it(string subtree, string[] expected)
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        await store.RecordAsync(job.Id, [.. Paths.Select(path => new LocalSnapshot(new RelativePath(path), 1, Stamp, null, null))], [], Stamp, Token);

        var listed = await store.ListPresentAsync(job.Id, [new RelativePath(subtree)], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<LocalSnapshot>, StoreError>>().Value.Select(snapshot => snapshot.Path.Value).Order(StringComparer.Ordinal).ShouldBe(expected);
    }

    [Fact]
    public async Task list_several_subtrees_in_one_read_with_each_file_once()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        await store.RecordAsync(job.Id, [.. Paths.Select(path => new LocalSnapshot(new RelativePath(path), 1, Stamp, null, null))], [], Stamp, Token);

        var listed = await store.ListPresentAsync(job.Id, [new RelativePath("docs/sub"), new RelativePath("docs"), new RelativePath("docs\u00e9"), new RelativePath("docs.txt"), new RelativePath("missing")], Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<LocalSnapshot>, StoreError>>().Value.Select(snapshot => snapshot.Path.Value).Order(StringComparer.Ordinal).ShouldBe(["docs", "docs.txt", "docs/a.txt", "docs/sub", "docs/sub/b.txt", "docs/sub2/c.txt", "docs\u00e9/z"]);
    }

    [Fact]
    public async Task record_the_same_new_file_from_concurrent_writers_once()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();

        foreach (var round in Enumerable.Range(0, 20))
        {
            var snapshot = new LocalSnapshot(new RelativePath($"new-{round}.txt"), 1, Stamp, null, null);
            var results = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => Task.Run(() => store.RecordAsync(job.Id, [snapshot], [], Stamp, Token), Token)));
            foreach (var result in results) result.ShouldBeOfType<Ok<Unit, StoreError>>();
        }

        var listed = await store.ListPresentAsync(job.Id, [default], Token);
        listed.ShouldBeOfType<Ok<IReadOnlyList<LocalSnapshot>, StoreError>>().Value.Count.ShouldBe(20);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        (await context.Items.CountAsync(Token)).ShouldBe(20);
    }

    [Fact]
    public async Task find_the_subtree_through_the_local_path_index()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await using var command = LocalObservationStore.ItemsUnder(context, job.Id, [new RelativePath("docs"), new RelativePath("other")]).CreateDbCommand();
        command.CommandText = "EXPLAIN QUERY PLAN " + command.CommandText;
        await context.Database.OpenConnectionAsync(Token);

        var plan = await QueryPlanAsync(command);

        plan.ShouldContain(detail => detail.Contains("INDEX IX_Items_SyncJobId_LocalPath (SyncJobId=? AND LocalPath>? AND LocalPath<?)"));
        plan.ShouldNotContain(detail => detail.StartsWith("SCAN") && !detail.Contains("VIRTUAL TABLE"));
    }

    [Fact]
    public async Task keep_a_new_local_file_a_rename_candidate_only_while_it_is_on_disk()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        var store = host.Services.GetRequiredService<ILocalObservationStore>();
        var path = new RelativePath("a.txt");

        await store.RecordAsync(job.Id, [new LocalSnapshot(path, 3, Stamp, null, null)], [], Stamp, Token);
        var seen = await CandidatePathsAsync(host, job.Id);
        await store.RecordAsync(job.Id, [], [path], Stamp.AddSeconds(1), Token);
        var deleted = await CandidatePathsAsync(host, job.Id);
        await store.RecordAsync(job.Id, [new LocalSnapshot(path, 4, Stamp.AddSeconds(2), null, null)], [], Stamp.AddSeconds(2), Token);
        var recreated = await CandidatePathsAsync(host, job.Id);

        seen.ShouldBe([path]);
        deleted.ShouldBeEmpty();
        recreated.ShouldBe([path]);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<ILocalObservationStore>().ListPresentAsync(job.Id, [default], cancelled.Token));
    }

    private static async Task<RelativePath[]> CandidatePathsAsync(PersistenceTestHost host, SyncJobId jobId)
        => [.. (await host.Services.GetRequiredService<IItemStateStore>().ListRenameCandidatesAsync(jobId, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Select(item => item.Path)];

    private static async Task<List<string>> QueryPlanAsync(DbCommand command)
    {
        var plan = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token))
            plan.Add(reader.GetString(3));

        return plan;
    }
}
