using System.Text;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class FileScopeShould : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId Docs = new("docs");

    private readonly string localRoot = Path.Combine(Path.GetTempPath(), $"cloudsync-file-scope-{Guid.NewGuid():N}");
    private readonly FakeCloudProvider provider = new(10);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(localRoot)) Directory.Delete(localRoot, recursive: true);
    }

    [Fact]
    public async Task download_only_the_selected_file_of_an_unsynced_folder()
    {
        await using var host = CreateHost();
        PutRemote("other", "Docs/other.txt", "other");

        await SyncedAsync(host);

        LocalFiles().ShouldBe(["Docs/a.txt"]);
        (await File.ReadAllTextAsync(Full("Docs/a.txt"), Token)).ShouldBe("first");
        await NothingLeftAsync(host);
    }

    [Fact]
    public async Task upload_a_local_change_of_the_file_and_nothing_beside_it()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        await File.WriteAllTextAsync(Full("Docs/a.txt"), "changed here", Token);
        await File.WriteAllTextAsync(Full("Docs/mine.txt"), "mine", Token);

        await RoundAsync(host);

        provider.Uploads.ShouldHaveSingleItem().Path.ShouldBe(new RelativePath("Docs/a.txt"));
        provider.Deletes.ShouldBeEmpty();
    }

    [Fact]
    public async Task download_a_remote_change_of_the_file()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        PutRemote("a", "Docs/a.txt", "changed there");

        await RoundAsync(host);

        (await File.ReadAllTextAsync(Full("Docs/a.txt"), Token)).ShouldBe("changed there");
        await NothingLeftAsync(host);
    }

    [Fact]
    public async Task follow_the_file_when_the_remote_renames_it()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        PutRemote("a", "Papers/b.txt", "first");

        await RoundAsync(host);

        LocalFiles().ShouldBe(["Papers/b.txt"]);
        (await ScopesAsync(host)).ShouldHaveSingleItem().Path.ShouldBe(new RelativePath("Papers/b.txt"));
        await NothingLeftAsync(host);
        (await OperationsAsync(host)).ShouldHaveSingleItem().Type.ShouldBe(OperationType.DownloadFile);
    }

    [Fact]
    public async Task delete_the_local_file_when_the_remote_deletes_it()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        provider.Files.Clear();

        await RoundAsync(host);

        LocalFiles().ShouldBeEmpty();
        await NothingLeftAsync(host);
    }

    [Fact]
    public async Task keep_the_file_when_the_provider_cannot_be_reached()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        provider.Files.Clear();
        provider.ScriptFailures(new Transient("offline"));

        await RoundAsync(host);

        LocalFiles().ShouldBe(["Docs/a.txt"]);
    }

    [Fact]
    public async Task follow_a_file_that_replaced_the_selected_one_at_its_path()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        provider.Files.Clear();
        PutRemote("a2", "Docs/a.txt", "replaced");

        await RoundAsync(host);

        (await File.ReadAllTextAsync(Full("Docs/a.txt"), Token)).ShouldBe("replaced");
        (await ScopesAsync(host)).ShouldHaveSingleItem().RemoteRootId.ShouldBe(new RemoteItemId("a2"));

        PutRemote("a2", "Docs/a.txt", "and changed again");
        await RoundAsync(host);

        (await File.ReadAllTextAsync(Full("Docs/a.txt"), Token)).ShouldBe("and changed again");
    }

    [Fact]
    public async Task keep_a_file_created_again_locally_after_the_remote_copy_was_deleted()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        File.Delete(Full("Docs/a.txt"));
        await RoundAsync(host);
        provider.Deletes.ShouldBe([new RemoteItemId("a")]);
        provider.Files.Clear();
        await RoundAsync(host);

        await File.WriteAllTextAsync(Full("Docs/a.txt"), "again", Token);
        await RoundAsync(host);
        provider.Uploads.ShouldHaveSingleItem();
        PutRemote("a3", "Docs/a.txt", "again", provider.Uploads[0].ModifiedUtc);
        await RoundAsync(host);
        await RoundAsync(host);

        LocalFiles().ShouldBe(["Docs/a.txt"]);
        provider.Uploads.Count.ShouldBe(1);
        (await ScopesAsync(host)).ShouldHaveSingleItem().RemoteRootId.ShouldBe(new RemoteItemId("a3"));
        await NothingLeftAsync(host);
    }

    [Fact]
    public async Task follow_an_uploaded_file_when_the_remote_renames_it()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        File.Delete(Full("Docs/a.txt"));
        await RoundAsync(host);
        provider.Files.Clear();
        await RoundAsync(host);
        await File.WriteAllTextAsync(Full("Docs/a.txt"), "again", Token);
        await RoundAsync(host);
        PutRemote("a3", "Docs/a.txt", "again", provider.Uploads.ShouldHaveSingleItem().ModifiedUtc);
        await RoundAsync(host);

        PutRemote("a3", "Docs/c.txt", "again", provider.Uploads[0].ModifiedUtc);
        await RoundAsync(host);

        LocalFiles().ShouldBe(["Docs/c.txt"]);
        provider.Uploads.Count.ShouldBe(1);
        await NothingLeftAsync(host);
    }

    [Fact]
    public async Task stop_following_the_file_and_keep_it_once_it_is_deselected()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        (await Scopes(host).RemoveAsync(new SyncScope(JobId, new RemoteItemId("a")), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        provider.Files.Clear();

        await RoundAsync(host);

        LocalFiles().ShouldBe(["Docs/a.txt"]);
        provider.Deletes.ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_a_deselected_file_of_a_synced_folder_deselected_when_the_remote_renames_it()
    {
        await using var host = CreateHost();
        await SeedAsync(host, new SyncScope(JobId, Docs, new RelativePath("Docs")), new SyncScope(JobId, new RemoteItemId("a"), new RelativePath("Docs/a.txt")) { IsExcluded = true, IsFile = true });
        provider.AddItem(Remote("docs", "Docs", 0, ItemType.Folder), Docs);
        provider.AddItem(PutRemote("a", "Docs/a.txt", "first") with { ParentRemoteItemId = Option.Some(Docs) }, Docs);
        await RoundAsync(host);
        LocalFiles().ShouldBeEmpty();
        provider.ScriptChanges(Docs, new ProviderChange(ChangeKind.Modified, new RemoteItemId("a"), PutRemote("a", "Docs/b.txt", "first") with { ParentRemoteItemId = Option.Some(Docs) }));

        await RoundAsync(host);

        LocalFiles().ShouldBeEmpty();
        (await ScopesAsync(host)).ShouldContain(scope => scope.IsExcluded && scope.IsFile && scope.Path == new RelativePath("Docs/b.txt"));
    }

    [Fact]
    public async Task leave_the_move_to_a_renamed_folder_that_a_folder_scope_has_yet_to_report()
    {
        await using var host = CreateHost();
        var file = PutRemote("a", "Docs/a.txt", "first") with { ParentRemoteItemId = Option.Some(Docs) };
        provider.Files[0] = file;
        await SeedAsync(host, new SyncScope(JobId, Docs, new RelativePath("Docs")), new SyncScope(JobId, file.RemoteItemId, file.Path) { IsFile = true });
        provider.AddItem(Remote("docs", "Docs", 0, ItemType.Folder), Docs);
        provider.AddItem(file, Docs);
        await RoundAsync(host);
        LocalFiles().ShouldBe(["Docs/a.txt"]);
        provider.Files[0] = file with { Path = new RelativePath("Papers/a.txt") };

        await RoundAsync(host);
        LocalFiles().ShouldBe(["Docs/a.txt"]);

        provider.ScriptChanges(Docs, new ProviderChange(ChangeKind.Modified, Docs, Remote("docs", "Papers", 0, ItemType.Folder)));
        await RoundAsync(host);
        await RoundAsync(host);

        LocalFiles().ShouldBe(["Papers/a.txt"]);
        (await ScopesAsync(host)).ShouldAllBe(scope => scope.Path.Value.StartsWith("Papers"));
        await NothingLeftAsync(host);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = CreateHost();
        await SyncedAsync(host);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<DeltaProcessingService>().ProcessJobAsync(JobId, cancelled.Token));
    }

    private static SyncJobId JobId { get; } = new(new Guid("00000000-0000-0000-0000-0000000000f1"));

    private DatabaseTestHost CreateHost()
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(provider);
            services.AddSingleton<ICrawlProgressSink>(new RecordingProgressSink());
            services.AddSyncEngine();
        });

    private static ProviderItem Remote(string id, string path, long size, ItemType type, DateTimeOffset? modified = null) => new(new RemoteItemId(id), new RelativePath(path), type, size, modified ?? Stamp);

    private ProviderItem PutRemote(string id, string path, string content, DateTimeOffset? modified = null)
    {
        var item = Remote(id, path, content.Length, ItemType.File, modified);
        provider.Files.RemoveAll(file => file.RemoteItemId == item.RemoteItemId);
        provider.Files.Add(item);
        provider.Contents[item.RemoteItemId] = Encoding.UTF8.GetBytes(content);

        return item;
    }

    private string Full(string path) => Path.Combine(localRoot, path);

    private List<string> LocalFiles() => [.. Directory.EnumerateFiles(localRoot, "*", SearchOption.AllDirectories).Select(file => Path.GetRelativePath(localRoot, file)).Order(StringComparer.Ordinal)];

    private async Task SyncedAsync(DatabaseTestHost host)
    {
        PutRemote("a", "Docs/a.txt", "first");
        await SeedAsync(host, new SyncScope(JobId, new RemoteItemId("a"), new RelativePath("Docs/a.txt")) { IsFile = true });
        await RoundAsync(host);
        LocalFiles().ShouldBe(["Docs/a.txt"]);
    }

    private async Task SeedAsync(DatabaseTestHost host, params SyncScope[] selected)
    {
        Directory.CreateDirectory(localRoot);
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", Stamp);
        var job = new SyncJob(JobId, account.Id, "OneDrive", localRoot, new RemoteItemId("root"), BootstrapMode.Merge, true, Stamp, Stamp);
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        foreach (var scope in selected) (await Scopes(host).AddAsync(scope, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    // One polling round as SyncRunner makes it, with the disk scanned as the watcher would before it and after a move.
    private static async Task RoundAsync(DatabaseTestHost host)
    {
        await ScanAsync(host);
        (await host.Services.GetRequiredService<InitialCrawler>().CrawlAsync(JobId, Token)).ShouldBeOfType<Ok<CrawlSummary, StoreError>>().Value.ScopesFailed.ShouldBe(0);
        (await host.Services.GetRequiredService<DeltaProcessingService>().ProcessJobAsync(JobId, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<RenamedFolderMover>().RunAsync(JobId, Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();
        await ScanAsync(host);
        await PlanAsync(host);
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        while ((await scheduler.RunOnceAsync(Token)) is Ok<bool, StoreError> { Value: true }) { }
    }

    private static async Task ScanAsync(DatabaseTestHost host)
    {
        var job = (await host.Services.GetRequiredService<ISyncJobStore>().GetAsync(JobId, Token)).ShouldBeOfType<Ok<SyncJob, StoreError>>().Value;
        (await host.Services.GetRequiredService<LocalObserver>().ScanAsync(job, default, Token)).ShouldBeOfType<Ok<Unit, LocalObservationError>>();
    }

    private static async Task<PlanSummary> PlanAsync(DatabaseTestHost host)
        => (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(JobId, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value;

    private static async Task NothingLeftAsync(DatabaseTestHost host)
    {
        await ScanAsync(host);
        (await PlanAsync(host)).ShouldBe(new PlanSummary(0, 0));
        (await OperationsAsync(host)).ShouldAllBe(operation => operation.Status == OperationStatus.Completed);
    }

    private static ISyncScopeStore Scopes(DatabaseTestHost host) => host.Services.GetRequiredService<ISyncScopeStore>();

    private static async Task<IReadOnlyList<SyncScope>> ScopesAsync(DatabaseTestHost host)
        => (await Scopes(host).ListAsync(JobId, Token)).ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value;

    private static async Task<IReadOnlyList<Operation>> OperationsAsync(DatabaseTestHost host)
        => (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;
}
