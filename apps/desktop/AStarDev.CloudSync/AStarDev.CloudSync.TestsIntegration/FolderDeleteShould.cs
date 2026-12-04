using System.Net;
using System.Runtime.Versioning;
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

    [Fact]
    public async Task remove_the_local_folders_of_a_remotely_deleted_folder_once_their_files_are_deleted()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);

        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await CleanUpAsync(host, job);
        Directory.Exists(Full("Docs/sub")).ShouldBeTrue();
        await RunAllAsync(host);
        await CleanUpAsync(host, job);

        Directory.Exists(Full("Docs")).ShouldBeFalse();
        File.Exists(Full("keep.txt")).ShouldBeTrue();
    }

    [Fact]
    public async Task remove_the_local_folders_after_daemon_restarts_between_the_delete_and_the_cleanup()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await ApplyFolderDeleteAsync(host, job, enumerator);

        await host.RestartAsync();
        await PlanAsync(host, job);
        await RunAllAsync(host);
        await host.RestartAsync();
        await CleanUpAsync(host, job);

        Directory.Exists(Full("Docs")).ShouldBeFalse();
    }

    [Fact]
    public async Task keep_the_folders_of_a_child_kept_by_a_conflict_until_the_conflict_is_resolved()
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

        await CleanUpAsync(host, job);

        File.Exists(Full("Docs/sub/b.txt")).ShouldBeTrue();
        var conflict = (await ConflictsAsync(host, job)).ShouldHaveSingleItem();
        (await host.Services.GetRequiredService<ConflictResolver>().ResolveAsync([conflict.Id], ConflictResolution.KeepRemote, Token)).ShouldHaveSingleItem().ShouldBeOfType<Ok<Unit, ResolutionError>>();
        await RunAllAsync(host);
        await CleanUpAsync(host, job);
        Directory.Exists(Full("Docs")).ShouldBeFalse();
    }

    [Fact]
    public async Task keep_the_folders_while_a_delete_under_them_is_dead_lettered()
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

        await CleanUpAsync(host, job);
        File.Delete(Full("Docs/sub/b.txt"));
        var deadLetter = (await DeadLettersAsync(host)).ShouldHaveSingleItem();
        (await host.Services.GetRequiredService<IOperationStore>().RequeueDeadLetterAsync(deadLetter.Id, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await RunAllAsync(host);
        await CleanUpAsync(host, job);

        Directory.Exists(Full("Docs")).ShouldBeFalse();
    }

    [Theory]
    [InlineData("Docs/untracked.txt")]
    [InlineData("Docs/.directory")]
    public async Task keep_a_folder_holding_an_untracked_file_and_forget_it(string untracked)
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await WriteLocalAsync(untracked, "mine");
        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        await CleanUpAsync(host, job);

        File.Exists(Full(untracked)).ShouldBeTrue();
        Directory.Exists(Full("Docs/sub")).ShouldBeFalse();
        File.Delete(Full(untracked));
        await CleanUpAsync(host, job);
        Directory.Exists(Full("Docs")).ShouldBeTrue();
    }

    [Fact]
    public async Task keep_a_folder_that_a_live_remote_folder_holds_again()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await ApplyFolderDeleteAsync(host, job, enumerator);
        var again = new ProviderItem(new RemoteItemId("FAKE!201"), new RelativePath("Docs"), ItemType.Folder, 0, Stamp);
        await ApplyChangeAsync(host, job, new ProviderChange(ChangeKind.Created, again.RemoteItemId, again));
        await PlanAsync(host, job);
        await RunAllAsync(host);

        await CleanUpAsync(host, job);

        Directory.Exists(Full("Docs")).ShouldBeTrue();
        Directory.Exists(Full("Docs/sub")).ShouldBeFalse();
    }

    [Fact]
    public async Task keep_folders_while_an_operation_outlives_the_row_of_a_file_under_them()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        File.Delete(Full("Docs/sub/b.txt"));
        await ObserverStartScanAsync(host, job);
        (await PlanAsync(host, job)).Queued.ShouldBe(1);
        await ApplyFolderDeleteAsync(host, job, enumerator);

        await CleanUpAsync(host, job);

        Directory.Exists(Full("Docs/sub")).ShouldBeTrue();
    }

    [Fact]
    public async Task never_remove_a_linked_folder_or_anything_it_leads_to()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);
        var outside = $"{localRoot}-outside";
        try
        {
            Directory.Delete(Full("Docs/sub"));
            Directory.Delete(Full("Docs"));
            Directory.CreateDirectory(Path.Combine(outside, "sub"));
            Directory.CreateSymbolicLink(Full("Docs"), outside);

            await CleanUpAsync(host, job);

            new DirectoryInfo(Full("Docs")).LinkTarget.ShouldBe(outside);
            Directory.Exists(Path.Combine(outside, "sub")).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(outside)) Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task leave_folders_outside_every_scope()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);
        (await host.Services.GetRequiredService<ISyncScopeStore>().RemoveAsync(new SyncScope(job, Root), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        await CleanUpAsync(host, job);

        Directory.Exists(Full("Docs/sub")).ShouldBeTrue();
    }

    [Fact]
    [SupportedOSPlatform("linux")]
    public async Task retry_a_folder_the_disk_refuses_to_remove_without_stopping_the_others()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var telemetry = new OneDriveTelemetry();
        var enumerator = Enumerator(telemetry);
        await SyncedTreeAsync(host, job, enumerator);
        Directory.CreateDirectory(Full("Another"));
        var another = new ProviderItem(new RemoteItemId("FAKE!301"), new RelativePath("Another"), ItemType.Folder, 0, Stamp);
        await ApplyChangeAsync(host, job, new ProviderChange(ChangeKind.Created, another.RemoteItemId, another));
        await ApplyChangeAsync(host, job, new ProviderChange(ChangeKind.Deleted, another.RemoteItemId));
        await ApplyFolderDeleteAsync(host, job, enumerator);
        await PlanAsync(host, job);
        await RunAllAsync(host);
        var mode = File.GetUnixFileMode(Full("Docs"));
        try
        {
            File.SetUnixFileMode(Full("Docs"), UnixFileMode.UserRead | UnixFileMode.UserExecute);

            await CleanUpAsync(host, job);

            Directory.Exists(Full("Docs/sub")).ShouldBeTrue();
            Directory.Exists(Full("Another")).ShouldBeFalse();
        }
        finally
        {
            File.SetUnixFileMode(Full("Docs"), mode);
        }

        await CleanUpAsync(host, job);
        Directory.Exists(Full("Docs")).ShouldBeFalse();
    }

    [Fact]
    public async Task remove_a_remotely_deleted_empty_folder_while_the_sync_runs()
    {
        var provider = new FakeCloudProvider(10);
        var folder = new ProviderItem(new RemoteItemId("empty"), new RelativePath("Empty"), ItemType.Folder, 0, Stamp);
        provider.AddItem(folder, Root);
        provider.ScriptChanges(Root, new ProviderChange(ChangeKind.Deleted, folder.RemoteItemId));
        await using var host = DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<ICloudProvider>(provider);
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<ICrawlProgressSink>(new RecordingProgressSink());
            services.AddSyncEngine();
            services.Configure<DeltaPollingOptions>(options => options.Interval = TimeSpan.FromMilliseconds(50));
        });
        var job = await SeedAsync(host);
        Directory.CreateDirectory(Full("Empty"));
        var runner = host.Services.GetRequiredService<SyncRunner>();

        await runner.StartAsync(job, Token);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(10);
        while (Directory.Exists(Full("Empty")) && DateTimeOffset.UtcNow < deadline) await Task.Delay(20, Token);
        await runner.StopAsync(job, Token);

        Directory.Exists(Full("Empty")).ShouldBeFalse();
    }

    private static async Task CleanUpAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<RemovedFolderCleanup>().RunAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

    private static async Task ApplyChangeAsync(DatabaseTestHost host, SyncJobId job, ProviderChange change)
        => (await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(new SyncScope(job, Root), [change], null, Stamp.AddHours(4), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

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
