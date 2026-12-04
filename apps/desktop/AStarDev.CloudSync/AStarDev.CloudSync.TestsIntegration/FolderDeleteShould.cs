using System.Net;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.OneDrive;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class FolderDeleteShould : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId Root = new("root");
    private static readonly Dictionary<string, string> Files = new() { ["Docs/a.txt"] = "0123456789", ["Docs/sub/b.txt"] = "abcde", ["keep.txt"] = "k" };

    private readonly string localRoot = Path.Combine(Path.GetTempPath(), $"cloudsync-folder-delete-{Guid.NewGuid():N}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(localRoot)) Directory.Delete(localRoot, recursive: true);
    }

    [Fact]
    public async Task forget_the_remote_side_of_the_children_of_a_folder_graph_reports_alone_but_keep_what_is_on_disk_and_the_baselines()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        var baselines = await KnownIdsAsync(host, job);

        await ApplyFolderDeleteAsync(host, job, enumerator);

        (await RemoteIdsAsync(host)).ShouldBe(["FAKE!105"]);
        var children = (await Items(host, job)).Where(item => item.Path.Value.StartsWith("Docs/", StringComparison.Ordinal)).ToList();
        children.Count.ShouldBe(2);
        children.ShouldAllBe(item => item.RemoteItemId.Value.Length == 0 && item.Remote == null && item.Local != null);
        (await KnownIdsAsync(host, job)).ShouldBe(baselines, ignoreOrder: true);
    }

    [Fact]
    public async Task delete_the_unchanged_local_files_of_a_folder_graph_reports_alone_without_a_rescan_and_upload_nothing_after_a_restart()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);

        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        File.Exists(Full("Docs/a.txt")).ShouldBeFalse();
        File.Exists(Full("Docs/sub/b.txt")).ShouldBeFalse();
        File.Exists(Full("keep.txt")).ShouldBeTrue();
        await ObserverStartScanAsync(host, job);
        (await PlanAsync(host, job)).ShouldBe(new PlanSummary(0, 0));
        (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot.Path.ShouldBe(new RelativePath("keep.txt"));
        (await Items(host, job)).ShouldHaveSingleItem().Path.ShouldBe(new RelativePath("keep.txt"));
    }

    [Fact]
    public async Task raise_a_conflict_instead_of_deleting_a_local_file_changed_inside_a_folder_deleted_remotely()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await WriteLocalAsync("Docs/sub/b.txt", "changed locally");
        await ObserverStartScanAsync(host, job);

        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        File.Exists(Full("Docs/a.txt")).ShouldBeFalse();
        (await File.ReadAllTextAsync(Full("Docs/sub/b.txt"), Token)).ShouldBe("changed locally");
        (await ConflictsAsync(host, job)).ShouldHaveSingleItem().Type.ShouldBe(ConflictType.KeepDelete);
        await ObserverStartScanAsync(host, job);
        (await PlanAsync(host, job)).ShouldBe(new PlanSummary(0, 0));
    }

    [Fact]
    public async Task delete_a_changed_file_once_the_user_keeps_the_remote_delete()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await WriteLocalAsync("Docs/sub/b.txt", "changed locally");
        await ObserverStartScanAsync(host, job);
        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        var conflict = (await ConflictsAsync(host, job)).ShouldHaveSingleItem();

        (await host.Services.GetRequiredService<ConflictResolver>().ResolveAsync([conflict.Id], ConflictResolution.KeepRemote, Token)).ShouldHaveSingleItem().ShouldBeOfType<Ok<Unit, ResolutionError>>();
        await RunAllAsync(host);

        File.Exists(Full("Docs/sub/b.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task never_delete_a_file_changed_since_the_observer_last_saw_it_even_when_size_and_time_match()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await WriteLocalAsync("Docs/sub/b.txt", "EDITS");

        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        (await File.ReadAllTextAsync(Full("Docs/sub/b.txt"), Token)).ShouldBe("EDITS");
        File.Exists(Full("Docs/a.txt")).ShouldBeFalse();
        (await DeadLettersAsync(host)).ShouldHaveSingleItem().Type.ShouldBe(OperationType.DeleteLocal);
    }

    [Fact]
    public async Task never_delete_a_file_the_observer_saw_change_after_its_delete_was_planned()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await WriteLocalAsync("Docs/sub/b.txt", "changed after planning");
        await ObserverStartScanAsync(host, job);

        await RunAllAsync(host);

        (await File.ReadAllTextAsync(Full("Docs/sub/b.txt"), Token)).ShouldBe("changed after planning");
        (await DeadLettersAsync(host)).ShouldHaveSingleItem().Type.ShouldBe(OperationType.DeleteLocal);
    }

    [Fact]
    public async Task never_delete_an_untracked_file_inside_a_folder_deleted_remotely()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await WriteLocalAsync("Docs/untracked.txt", "mine");

        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        File.Exists(Full("Docs/untracked.txt")).ShouldBeTrue();
    }

    [Fact]
    public async Task never_delete_through_a_folder_that_has_become_a_link()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        var outside = $"{localRoot}-outside";
        try
        {
            Directory.Move(Full("Docs"), outside);
            Directory.CreateSymbolicLink(Full("Docs"), outside);

            await ApplyFolderDeleteAsync(host, job, enumerator);
            await PlanAsync(host, job);
            await RunAllAsync(host);

            File.Exists(Path.Combine(outside, "a.txt")).ShouldBeTrue();
            File.Exists(Path.Combine(outside, "sub", "b.txt")).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(outside)) Directory.Delete(outside, recursive: true);
        }
    }

    private string Full(string path) => Path.Combine(localRoot, path);

    private async Task ObserverStartScanAsync(DatabaseTestHost host, SyncJobId job)
    {
        var stored = (await host.Services.GetRequiredService<ISyncJobStore>().GetAsync(job, Token)).ShouldBeOfType<Ok<SyncJob, StoreError>>().Value;
        (await host.Services.GetRequiredService<LocalObserver>().ScanAsync(stored, default, Token)).ShouldBeOfType<Ok<Unit, LocalObservationError>>();
    }

    private static async Task<IReadOnlyList<Conflict>> ConflictsAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IConflictStore>().ListOpenAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<Conflict>, StoreError>>().Value;

    private static async Task<List<Operation>> DeadLettersAsync(DatabaseTestHost host)
        => [.. (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value.Where(operation => operation.Status == OperationStatus.DeadLetter)];

    private static DatabaseTestHost CreateHost()
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(new FakeCloudProvider(10));
            services.AddSyncEngine();
        });

    private static RootEnumerator Enumerator(OneDriveTelemetry telemetry)
    {
        var handler = new QueuedGraphHandler().Then(HttpStatusCode.OK, Fixture("graph-delta-folder-tree.json")).Then(HttpStatusCode.OK, Fixture("graph-delta-folder-only-delete.json"));

        return new RootEnumerator(new HttpClient(handler) { BaseAddress = new Uri("https://graph.test/v1.0/") }, telemetry);
    }

    private static string Fixture(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private async Task<SyncJobId> SeedAsync(DatabaseTestHost host)
    {
        Directory.CreateDirectory(localRoot);
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", Stamp);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", localRoot, Root, BootstrapMode.Merge, true, Stamp, Stamp);
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, Root), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job.Id;
    }

    private async Task SyncedTreeAsync(DatabaseTestHost host, SyncJobId job, RootEnumerator enumerator)
    {
        var page = (await enumerator.GetSnapshotAsync(Root, null, Token)).ShouldBeOfType<Ok<ProviderSnapshotPage, ProviderError>>().Value;
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, Root), page.Items, CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        foreach (var (path, content) in Files)
            await WriteLocalAsync(path, content);

        await ObserverStartScanAsync(host, job);
        foreach (var item in await Items(host, job))
            await CommitKnownAsync(host, job, item.ItemId, new KnownSnapshot(item.Path, Files[item.Path.Value].Length, Stamp, null, item.Local?.Fingerprint));
    }

    private static async Task ApplyFolderDeleteAsync(DatabaseTestHost host, SyncJobId job, RootEnumerator enumerator)
    {
        var page = (await enumerator.GetDeltasAsync(Root, new DeltaToken("https://graph.test/v1.0/me/drive/root/delta?token=after-tree"), null, Token)).ShouldBeOfType<Ok<ProviderDeltaPage, ProviderError>>().Value;
        page.Changes.ShouldHaveSingleItem().Kind.ShouldBe(ChangeKind.Deleted);
        (await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(new SyncScope(job, Root), page.Changes, page.DeltaToken, Stamp.AddHours(3), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private async Task WriteLocalAsync(string path, string content)
    {
        var full = Path.Combine(localRoot, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, content, Token);
        File.SetLastWriteTimeUtc(full, Stamp.UtcDateTime);
    }

    private static async Task CommitKnownAsync(DatabaseTestHost host, SyncJobId job, ItemId item, KnownSnapshot known)
    {
        var store = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        (await store.StageAsync(job, operation, item, known, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await store.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task<PlanSummary> PlanAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value;

    private static async Task RunAllAsync(DatabaseTestHost host)
    {
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        while ((await scheduler.RunOnceAsync(Token)) is Ok<bool, StoreError> { Value: true }) { }
    }

    private static async Task<IReadOnlyList<StoredItem>> Items(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

    private static async Task<IReadOnlyList<KnownEntry>> KnownAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value;

    private static async Task<List<ItemId>> KnownIdsAsync(DatabaseTestHost host, SyncJobId job) => [.. (await KnownAsync(host, job)).Select(entry => entry.ItemId)];

    private static async Task<List<string>> RemoteIdsAsync(DatabaseTestHost host)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

        return [.. (await context.Items.Where(row => row.RemoteItemId != new RemoteItemId(string.Empty)).Select(row => row.RemoteItemId).ToListAsync(Token)).Select(id => id.Value).Order(StringComparer.Ordinal)];
    }
}
