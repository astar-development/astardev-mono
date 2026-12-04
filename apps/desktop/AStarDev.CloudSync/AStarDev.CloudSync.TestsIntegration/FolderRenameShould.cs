using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class FolderRenameShould : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId Root = new("root");
    private static readonly Dictionary<string, string> Files = new() { ["Docs/a.txt"] = "0123456789", ["Docs/sub/b.txt"] = "abcde", ["keep.txt"] = "k" };

    private readonly string localRoot = Path.Combine(Path.GetTempPath(), $"cloudsync-folder-rename-{Guid.NewGuid():N}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(localRoot)) Directory.Delete(localRoot, recursive: true);
    }

    [Fact]
    public async Task update_every_descendant_path_and_move_the_local_folder_once()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);

        await ApplyAsync(host, job, Renamed("docs", "Papers"));

        (await PathsAsync(host, job)).ShouldBe(["Papers", "Papers/a.txt", "Papers/sub", "Papers/sub/b.txt", "keep.txt"]);
        var pending = (await PendingAsync(host, job)).ShouldHaveSingleItem();
        pending.From.ShouldBe(new RelativePath("Docs"));
        pending.To.ShouldBe(new RelativePath("Papers"));

        (await MoveAsync(host, job)).ShouldBeTrue();

        Directory.Exists(Full("Docs")).ShouldBeFalse();
        File.Exists(Full("Papers/sub/b.txt")).ShouldBeTrue();
        (await PendingAsync(host, job)).ShouldBeEmpty();
        await ScanAsync(host, job);
        (await PlanAsync(host, job)).ShouldBe(new PlanSummary(0, 0));
        (await KnownPathsAsync(host, job)).ShouldBe(["Papers/a.txt", "Papers/sub/b.txt", "keep.txt"]);
    }

    [Fact]
    public async Task ignore_both_folders_in_a_scan_made_before_the_move()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);
        await ApplyAsync(host, job, Renamed("docs", "Papers"));

        await ScanAsync(host, job);
        await MoveAsync(host, job);
        await ScanAsync(host, job);

        (await PlanAsync(host, job)).ShouldBe(new PlanSummary(0, 0));
    }

    [Fact]
    public async Task move_an_untracked_file_with_the_folder_and_keep_its_row_with_it()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);
        await WriteLocalAsync("Docs/mine.txt", "mine");
        await ScanAsync(host, job);

        await ApplyAsync(host, job, Renamed("docs", "Papers"));
        await MoveAsync(host, job);

        File.Exists(Full("Papers/mine.txt")).ShouldBeTrue();
        (await PathsAsync(host, job)).ShouldContain("Papers/mine.txt");
        (await PathsAsync(host, job)).ShouldNotContain("Docs/mine.txt");
    }

    [Fact]
    public async Task move_a_renamed_parent_before_its_renamed_child_whatever_order_they_are_listed_in()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);

        await ApplyAsync(host, job, Renamed("sub", "Papers/inner"), Renamed("docs", "Papers"));
        (await MoveAsync(host, job)).ShouldBeTrue();

        File.Exists(Full("Papers/inner/b.txt")).ShouldBeTrue();
        File.Exists(Full("Papers/a.txt")).ShouldBeTrue();
        await ScanAsync(host, job);
        (await PlanAsync(host, job)).ShouldBe(new PlanSummary(0, 0));
    }

    [Fact]
    public async Task remove_the_descendants_of_a_renamed_then_deleted_folder_and_none_of_another_folder_now_at_its_old_path()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);
        await ApplyAsync(host, job, Renamed("docs", "Papers"));
        await ApplyAsync(host, job, Created("docs2", "Docs", ItemType.Folder, null), Created("other", "Docs/other.txt", ItemType.File, "docs2"));

        await ApplyAsync(host, job, new ProviderChange(ChangeKind.Deleted, new RemoteItemId("docs")));
        (await MoveAsync(host, job)).ShouldBeTrue();
        await PlanAsync(host, job);
        await RunAllAsync(host);

        File.Exists(Full("Papers/a.txt")).ShouldBeFalse();
        File.Exists(Full("Papers/sub/b.txt")).ShouldBeFalse();
        File.Exists(Full("keep.txt")).ShouldBeTrue();
        (await PathsAsync(host, job)).ShouldContain("Docs/other.txt");
    }

    [Fact]
    public async Task touch_nothing_and_run_no_operation_while_the_target_is_occupied()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);
        await WriteLocalAsync("Papers/theirs.txt", "theirs");
        await ApplyAsync(host, job, Renamed("docs", "Papers"));
        File.Delete(Full("keep.txt"));
        await ScanAsync(host, job);
        await PlanAsync(host, job);

        (await MoveAsync(host, job)).ShouldBeFalse();
        await RunAllAsync(host);

        File.Exists(Full("Docs/a.txt")).ShouldBeTrue();
        File.Exists(Full("Papers/theirs.txt")).ShouldBeTrue();
        (await PendingAsync(host, job)).ShouldHaveSingleItem();
        (await OperationsAsync(host)).ShouldAllBe(operation => operation.Status == OperationStatus.Pending);

        Directory.Delete(Full("Papers"), recursive: true);
        (await MoveAsync(host, job)).ShouldBeTrue();
        File.Exists(Full("Papers/a.txt")).ShouldBeTrue();
    }

    [Fact]
    public async Task never_move_a_folder_that_has_become_a_link()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);
        var outside = $"{localRoot}-outside";
        try
        {
            Directory.Move(Full("Docs"), outside);
            Directory.CreateSymbolicLink(Full("Docs"), outside);
            await ApplyAsync(host, job, Renamed("docs", "Papers"));

            (await MoveAsync(host, job)).ShouldBeFalse();

            new DirectoryInfo(Full("Docs")).LinkTarget.ShouldBe(outside);
            File.Exists(Path.Combine(outside, "a.txt")).ShouldBeTrue();
        }
        finally
        {
            if (Directory.Exists(outside)) Directory.Delete(outside, recursive: true);
        }
    }

    [Fact]
    public async Task keep_an_excluded_folder_excluded_after_the_folder_above_it_is_renamed()
    {
        await using var host = CreateHost();
        var job = await SyncedTreeAsync(host);
        var scopes = host.Services.GetRequiredService<ISyncScopeStore>();
        (await scopes.AddAsync(new SyncScope(job, new RemoteItemId("private"), new RelativePath("Docs/private")) { IsExcluded = true }, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await WriteLocalAsync("Docs/private/secret.txt", "secret");

        await ApplyAsync(host, job, Renamed("docs", "Papers"));
        await MoveAsync(host, job);
        await ScanAsync(host, job);

        (await PlanAsync(host, job)).ShouldBe(new PlanSummary(0, 0));
        (await scopes.ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldContain(scope => scope.Path == new RelativePath("Papers/private"));
    }

    [Fact]
    public async Task move_the_local_folder_while_the_sync_runs()
    {
        var provider = new FakeCloudProvider(10);
        var folder = Item("empty", "Empty", ItemType.Folder, null);
        provider.AddItem(folder, Root);
        provider.ScriptChanges(Root, new ProviderChange(ChangeKind.Modified, folder.RemoteItemId, Item("empty", "Renamed", ItemType.Folder, null)));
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
        while (!Directory.Exists(Full("Renamed")) && DateTimeOffset.UtcNow < deadline) await Task.Delay(20, Token);
        await runner.StopAsync(job, Token);

        Directory.Exists(Full("Renamed")).ShouldBeTrue();
        Directory.Exists(Full("Empty")).ShouldBeFalse();
    }

    private static DatabaseTestHost CreateHost()
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(new FakeCloudProvider(10));
            services.AddSyncEngine();
        });

    private static ProviderItem Item(string id, string path, ItemType type, string? parent)
        => new(new RemoteItemId(id), new RelativePath(path), type, type == ItemType.Folder ? 0 : Files.GetValueOrDefault(path, "x").Length, Stamp) { ParentRemoteItemId = parent is null ? Option.None<RemoteItemId>() : Option.Some(new RemoteItemId(parent)) };

    private static ProviderChange Created(string id, string path, ItemType type, string? parent) => new(ChangeKind.Created, new RemoteItemId(id), Item(id, path, type, parent));

    private static ProviderChange Renamed(string id, string path) => new(ChangeKind.Modified, new RemoteItemId(id), Item(id, path, ItemType.Folder, id == "sub" ? "docs" : null));

    private string Full(string path) => Path.Combine(localRoot, path);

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

    private async Task<SyncJobId> SyncedTreeAsync(DatabaseTestHost host)
    {
        var job = await SeedAsync(host);
        List<ProviderItem> tree = [Item("docs", "Docs", ItemType.Folder, null), Item("a", "Docs/a.txt", ItemType.File, "docs"), Item("sub", "Docs/sub", ItemType.Folder, "docs"), Item("b", "Docs/sub/b.txt", ItemType.File, "sub"), Item("keep", "keep.txt", ItemType.File, null)];
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, Root), tree, new CrawlCheckpoint(null, tree.Count, true, null), Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        foreach (var (path, content) in Files)
            await WriteLocalAsync(path, content);

        await ScanAsync(host, job);
        var known = host.Services.GetRequiredService<IKnownSnapshotStore>();
        foreach (var item in (await ItemsAsync(host, job)).Where(item => item.Local is not null))
        {
            var operation = new OperationId(Guid.NewGuid());
            (await known.StageAsync(job, operation, item.ItemId, new KnownSnapshot(item.Path, Files[item.Path.Value].Length, Stamp, null, item.Local!.Fingerprint), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
            (await known.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        }

        return job;
    }

    private static async Task ApplyAsync(DatabaseTestHost host, SyncJobId job, params ProviderChange[] changes)
        => (await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(new SyncScope(job, Root), changes, new DeltaToken("next"), Stamp.AddHours(1), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

    private async Task WriteLocalAsync(string path, string content)
    {
        var full = Full(path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, content, Token);
        File.SetLastWriteTimeUtc(full, Stamp.UtcDateTime);
    }

    private static async Task ScanAsync(DatabaseTestHost host, SyncJobId job)
    {
        var stored = (await host.Services.GetRequiredService<ISyncJobStore>().GetAsync(job, Token)).ShouldBeOfType<Ok<SyncJob, StoreError>>().Value;
        (await host.Services.GetRequiredService<LocalObserver>().ScanAsync(stored, default, Token)).ShouldBeOfType<Ok<Unit, LocalObservationError>>();
    }

    private static async Task<bool> MoveAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<RenamedFolderMover>().RunAsync(job, Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value;

    private static async Task<IReadOnlyList<FolderMove>> PendingAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IFolderMoveStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<PendingFolderMoves, StoreError>>().Value.Moves;

    private static async Task<PlanSummary> PlanAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value;

    private static async Task RunAllAsync(DatabaseTestHost host)
    {
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        while ((await scheduler.RunOnceAsync(Token)) is Ok<bool, StoreError> { Value: true }) { }
    }

    private static async Task<IReadOnlyList<StoredItem>> ItemsAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

    private static async Task<List<string>> PathsAsync(DatabaseTestHost host, SyncJobId job)
    {
        await using var context = await host.Services.GetRequiredService<Microsoft.EntityFrameworkCore.IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);

        return [.. context.Items.Where(row => row.SyncJobId == job).AsEnumerable().Select(row => row.LocalPath.Value).Order(StringComparer.Ordinal)];
    }

    private static async Task<List<string>> KnownPathsAsync(DatabaseTestHost host, SyncJobId job)
        => [.. (await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value.Select(entry => entry.Snapshot.Path.Value).Order(StringComparer.Ordinal)];

    private static async Task<IReadOnlyList<Operation>> OperationsAsync(DatabaseTestHost host)
        => (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;
}
