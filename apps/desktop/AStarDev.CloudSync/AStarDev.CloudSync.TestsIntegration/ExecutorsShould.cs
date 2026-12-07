using System.Net;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.OneDrive;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class ExecutorsShould : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset LocalStamp = Stamp.AddHours(3).AddTicks(1_234_567);
    private static readonly DateTimeOffset OneDriveStamp = Stamp.AddDays(1).AddSeconds(42);
    private static readonly RemoteItemId Root = new("root");
    private static readonly TimeSpan RetryDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan TransferTimeout = TimeSpan.FromMilliseconds(200);

    private readonly string localRoot = Path.Combine(Path.GetTempPath(), $"cloudsync-executors-{Guid.NewGuid():N}");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (Directory.Exists(localRoot)) Directory.Delete(localRoot, recursive: true);
    }

    [Fact]
    public async Task download_a_remote_file()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "hello"u8.ToArray();
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "docs/a.txt", 5);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        (await File.ReadAllTextAsync(Path.Combine(localRoot, "docs", "a.txt"), Token)).ShouldBe("hello");
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Completed);
        (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot.Path.ShouldBe(new RelativePath("docs/a.txt"));
    }

    [Fact]
    public async Task record_a_downloaded_file_so_the_next_scan_neither_reads_nor_writes_it()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "hello"u8.ToArray();
        var disk = new CountingLocalFileSystem();
        await using var host = CreateHost(provider, disk);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "docs/a.txt", 5);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        var local = (await Items(host, job)).ShouldHaveSingleItem().Local.ShouldNotBeNull();
        local.Fingerprint.ShouldBe(await PhysicalLocalFileSystem.HashAsync(Path.Combine(localRoot, "docs", "a.txt"), Token));
        (await host.Services.GetRequiredService<IItemStateStore>().ListRenameCandidatesAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.ShouldBeEmpty();
        var version = host.Services.GetRequiredService<IPlanInputVersion>().Version;

        await ScanAsync(host, job);

        disk.Fingerprinted.ShouldBe(0);
        host.Services.GetRequiredService<IPlanInputVersion>().Version.ShouldBe(version);
    }

    [Fact]
    public async Task still_upload_a_change_made_to_a_downloaded_file()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "hello"u8.ToArray();
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        await File.WriteAllTextAsync(Path.Combine(localRoot, "a.txt"), "edited", Token);
        await ScanAsync(host, job);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        System.Text.Encoding.UTF8.GetString(provider.Uploads.ShouldHaveSingleItem().Content).ShouldBe("edited");
    }

    [Fact]
    public async Task set_the_modified_time_of_a_downloaded_file_to_the_remote_modified_time()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "hello"u8.ToArray();
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        File.GetLastWriteTimeUtc(Path.Combine(localRoot, "a.txt")).ShouldBe(Stamp.UtcDateTime);
    }

    [Fact]
    public async Task replace_a_file_atomically_and_leave_no_temporary_file()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "new content"u8.ToArray();
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 11);
        var item = (await Items(host, job)).Single().ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("a.txt"), 3, Stamp.AddDays(-1), null, null));
        await File.WriteAllTextAsync(Path.Combine(localRoot, "a.txt"), "old", Token);
        File.SetLastWriteTimeUtc(Path.Combine(localRoot, "a.txt"), Stamp.UtcDateTime.AddDays(-1));
        await RecordLocalAsync(host, job, "a.txt", 3, Stamp.AddDays(-1));
        await PlanAsync(host, job);

        await RunAllAsync(host);

        (await File.ReadAllTextAsync(Path.Combine(localRoot, "a.txt"), Token)).ShouldBe("new content");
        Directory.GetFiles(localRoot).Select(Path.GetFileName).ShouldBe(["a.txt"]);
    }

    [Fact]
    public async Task upload_a_local_file()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        var modified = Stamp.AddHours(3);
        await WriteLocalAsync(host, job, "notes/b.txt", "payload", modified);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        var upload = provider.Uploads.ShouldHaveSingleItem();
        upload.Path.ShouldBe(new RelativePath("notes/b.txt"));
        System.Text.Encoding.UTF8.GetString(upload.Content).ShouldBe("payload");
        upload.ModifiedUtc.ShouldBe(modified);
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Completed);
        (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot.Path.ShouldBe(new RelativePath("notes/b.txt"));
    }

    [Fact]
    public async Task record_the_local_file_it_uploaded_as_the_baseline_when_the_file_changed_after_planning()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await WriteLocalAsync(host, job, "notes/b.txt", "payload", Stamp.AddHours(3));
        await PlanAsync(host, job);
        var edited = Stamp.AddHours(4);
        await WriteLocalAsync(host, job, "notes/b.txt", "edited payload", edited);

        await RunAllAsync(host);

        System.Text.Encoding.UTF8.GetString(provider.Uploads.ShouldHaveSingleItem().Content).ShouldBe("edited payload");
        var known = (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot;
        known.Size.ShouldBe("edited payload".Length);
        known.ModifiedUtc.ShouldBe(edited);
    }

    [Fact]
    public async Task record_the_remote_file_it_downloaded_as_the_baseline_when_the_file_changed_after_planning()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "hello world"u8.ToArray();
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);
        await AddRemoteAsync(host, job, "r1", "a.txt", 11);

        await RunAllAsync(host);

        (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot.Size.ShouldBe(11);
    }

    [Fact]
    public async Task retry_a_onedrive_download_whose_stream_stalls_and_finish_it_on_the_next_attempt()
    {
        var time = new ManualTimeProvider(Stamp.AddDays(1));
        var graph = new QueuedGraphHandler()
            .Then(HttpStatusCode.OK, new StreamContent(new StalledStream()))
            .Then(HttpStatusCode.OK, new ByteArrayContent("hello"u8.ToArray()));
        await using var host = CreateOneDriveHost(graph, time);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await RunOnceAsync(scheduler, expectProcessed: true);
        var afterStall = (await Operations(host)).ShouldHaveSingleItem();
        time.Advance(RetryDelay);
        await RunOnceAsync(scheduler, expectProcessed: true);

        afterStall.Status.ShouldBe(OperationStatus.Pending);
        afterStall.Attempts.ShouldBe(1);
        afterStall.NextAttemptUtc.ShouldBe(Stamp.AddDays(1).Add(RetryDelay));
        afterStall.LastError.ShouldNotBeNull().ShouldContain("No bytes arrived");
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Completed);
        (await File.ReadAllTextAsync(Path.Combine(localRoot, "a.txt"), Token)).ShouldBe("hello");
        Directory.GetFiles(localRoot).Select(Path.GetFileName).ShouldBe(["a.txt"]);
    }

    [Fact]
    public async Task retry_a_onedrive_upload_whose_request_times_out_and_finish_it_on_the_next_attempt()
    {
        var time = new ManualTimeProvider(Stamp.AddDays(1));
        var graph = new QueuedGraphHandler()
            .ThenHang()
            .Then(HttpStatusCode.OK, """{ "id": "r9", "name": "b.txt", "size": 7, "lastModifiedDateTime": "2026-11-22T03:00:00Z" }""")
            .Then(HttpStatusCode.OK, """{ "id": "r9", "name": "b.txt", "size": 7, "lastModifiedDateTime": "2026-11-22T03:00:01Z" }""");
        await using var host = CreateOneDriveHost(graph, time);
        var job = await SeedAsync(host);
        await WriteLocalAsync(host, job, "b.txt", "payload", Stamp.AddHours(3));
        await PlanAsync(host, job);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();

        await RunOnceAsync(scheduler, expectProcessed: true);
        var afterTimeout = (await Operations(host)).ShouldHaveSingleItem();
        time.Advance(RetryDelay);
        await RunOnceAsync(scheduler, expectProcessed: true);

        afterTimeout.Status.ShouldBe(OperationStatus.Pending);
        afterTimeout.Attempts.ShouldBe(1);
        afterTimeout.NextAttemptUtc.ShouldBe(Stamp.AddDays(1).Add(RetryDelay));
        afterTimeout.LastError.ShouldNotBeNull().ShouldContain("timed out");
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Completed);
        (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot.Path.ShouldBe(new RelativePath("b.txt"));
    }

    [Fact]
    public async Task not_download_a_new_file_it_uploaded_when_the_next_delta_reports_the_modified_time_onedrive_gave_it()
    {
        var graph = new QueuedGraphHandler()
            .Then(HttpStatusCode.Created, DriveItemJson("r9", "b.txt", 7, OneDriveStamp.AddSeconds(-1)))
            .Then(HttpStatusCode.OK, DriveItemJson("r9", "b.txt", 7, OneDriveStamp));
        await using var host = CreateOneDriveHost(graph, new ManualTimeProvider(Stamp.AddDays(1)));
        var job = await SeedAsync(host);
        await WriteLocalAsync(host, job, "b.txt", "payload", LocalStamp);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        await ApplyDeltaAsync(host, job, new ProviderChange(ChangeKind.Created, new RemoteItemId("r9"), new ProviderItem(new RemoteItemId("r9"), new RelativePath("b.txt"), ItemType.File, 7, OneDriveStamp)));

        (await PlanCountAsync(host, job)).ShouldBe(0);
        (await Operations(host)).ShouldHaveSingleItem().Type.ShouldBe(OperationType.UploadFile);
        (await File.ReadAllTextAsync(Path.Combine(localRoot, "b.txt"), Token)).ShouldBe("payload");
    }

    [Fact]
    public async Task not_download_an_edited_file_it_uploaded_when_the_next_delta_reports_the_modified_time_onedrive_gave_it()
    {
        var graph = new QueuedGraphHandler()
            .Then(HttpStatusCode.OK, DriveItemJson("r1", "a.txt", 6, OneDriveStamp.AddSeconds(-1)))
            .Then(HttpStatusCode.OK, DriveItemJson("r1", "a.txt", 6, OneDriveStamp));
        await using var host = CreateOneDriveHost(graph, new ManualTimeProvider(Stamp.AddDays(1)));
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await WriteLocalAsync(host, job, "a.txt", "hello", Stamp);
        var item = (await Items(host, job)).Single(stored => stored.RemoteItemId == new RemoteItemId("r1")).ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("a.txt"), 5, Stamp, null, new ContentFingerprint("fp5")));
        await WriteLocalAsync(host, job, "a.txt", "edited", LocalStamp);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        await ApplyDeltaAsync(host, job, new ProviderChange(ChangeKind.Modified, new RemoteItemId("r1"), new ProviderItem(new RemoteItemId("r1"), new RelativePath("a.txt"), ItemType.File, 6, OneDriveStamp)));

        (await PlanCountAsync(host, job)).ShouldBe(0);
        (await Operations(host)).ShouldHaveSingleItem().Type.ShouldBe(OperationType.UploadFile);
        (await File.ReadAllTextAsync(Path.Combine(localRoot, "a.txt"), Token)).ShouldBe("edited");
    }

    [Fact]
    public async Task still_download_a_file_changed_remotely_after_it_was_uploaded()
    {
        var graph = new QueuedGraphHandler()
            .Then(HttpStatusCode.Created, DriveItemJson("r9", "b.txt", 7, OneDriveStamp.AddSeconds(-1)))
            .Then(HttpStatusCode.OK, DriveItemJson("r9", "b.txt", 7, OneDriveStamp));
        await using var host = CreateOneDriveHost(graph, new ManualTimeProvider(Stamp.AddDays(1)));
        var job = await SeedAsync(host);
        await WriteLocalAsync(host, job, "b.txt", "payload", LocalStamp);
        await PlanAsync(host, job);
        await RunAllAsync(host);

        await ApplyDeltaAsync(host, job, new ProviderChange(ChangeKind.Modified, new RemoteItemId("r9"), new ProviderItem(new RemoteItemId("r9"), new RelativePath("b.txt"), ItemType.File, 7, OneDriveStamp.AddMinutes(5))));

        (await PlanCountAsync(host, job)).ShouldBe(1);
        (await Operations(host)).Select(operation => operation.Type).ShouldBe([OperationType.UploadFile, OperationType.DownloadFile], ignoreOrder: true);
    }

    [Fact]
    public async Task dead_letter_an_access_denied_file_and_continue()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await WriteLocalAsync(host, job, "a-locked.txt", "secret", Stamp);
        await WriteLocalAsync(host, job, "b-open.txt", "fine", Stamp);
        await PlanAsync(host, job);
        await using var lockedHandle = new FileStream(Path.Combine(localRoot, "a-locked.txt"), FileMode.Open, FileAccess.ReadWrite, FileShare.None);

        await RunAllAsync(host);

        var operations = await Operations(host);
        operations.Count.ShouldBe(2);
        operations.Count(operation => operation.Status == OperationStatus.DeadLetter).ShouldBe(1);
        operations.Count(operation => operation.Status == OperationStatus.Completed).ShouldBe(1);
        provider.Uploads.ShouldHaveSingleItem().Path.ShouldBe(new RelativePath("b-open.txt"));
        (await KnownAsync(host, job)).ShouldHaveSingleItem().Snapshot.Path.ShouldBe(new RelativePath("b-open.txt"));
    }

    [Fact]
    public async Task rename_a_remote_item_to_the_new_local_path()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "old/a.txt", 10);
        var item = (await Items(host, job)).Single().ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("old/a.txt"), 10, Stamp, null, new ContentFingerprint("fp10")));
        await RecordLocalAsync(host, job, "new/a.txt", 10, Stamp);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        provider.Renames.ShouldHaveSingleItem().ShouldBe((new RemoteItemId("r1"), new RelativePath("new/a.txt")));
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Completed);
    }

    [Fact]
    public async Task rename_a_local_file_to_the_new_remote_path_without_overwriting()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "new/a.txt", 10);
        var item = (await Items(host, job)).Single().ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("old/a.txt"), 10, Stamp, null, new ContentFingerprint("fp10")));
        Directory.CreateDirectory(Path.Combine(localRoot, "old"));
        await File.WriteAllTextAsync(Path.Combine(localRoot, "old", "a.txt"), "0123456789", Token);
        await RecordLocalAsync(host, job, "old/a.txt", 10, Stamp);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        (await File.ReadAllTextAsync(Path.Combine(localRoot, "new", "a.txt"), Token)).ShouldBe("0123456789");
        File.Exists(Path.Combine(localRoot, "old", "a.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task delete_a_remote_item_the_user_deleted_locally()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 10);
        var item = (await Items(host, job)).Single().ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("a.txt"), 10, Stamp, null, null));
        await RecordLocalAsync(host, job, "a.txt", 10, Stamp);
        (await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job, [], [new RelativePath("a.txt")], Stamp.AddHours(3), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await PlanAsync(host, job);

        await RunAllAsync(host);

        provider.Deletes.ShouldHaveSingleItem().ShouldBe(new RemoteItemId("r1"));
        (await KnownAsync(host, job)).ShouldBeEmpty();
    }

    [Fact]
    public async Task keep_a_remote_item_whose_file_is_on_disk_and_dead_letter_the_delete()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 10);
        var item = (await Items(host, job)).Single().ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("a.txt"), 10, Stamp, null, null));
        await RecordLocalAsync(host, job, "a.txt", 10, Stamp);
        (await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job, [], [new RelativePath("a.txt")], Stamp.AddHours(3), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await PlanAsync(host, job);
        Directory.CreateDirectory(localRoot);
        await File.WriteAllTextAsync(Path.Combine(localRoot, "a.txt"), "still here", Token);

        await RunAllAsync(host);

        provider.Deletes.ShouldBeEmpty();
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.DeadLetter);
    }

    [Fact]
    public async Task delete_a_local_file_the_user_deleted_remotely_without_a_rescan_and_upload_nothing_after_a_restart()
    {
        var provider = new FakeCloudProvider(10);
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 10);
        var item = (await Items(host, job)).Single().ItemId;
        await CommitKnownAsync(host, job, item, new KnownSnapshot(new RelativePath("a.txt"), 10, Stamp, null, null));
        await File.WriteAllTextAsync(Path.Combine(localRoot, "a.txt"), "0123456789", Token);
        File.SetLastWriteTimeUtc(Path.Combine(localRoot, "a.txt"), Stamp.UtcDateTime);
        await ObserverStartScanAsync(host, job);
        var deleted = new ProviderChange(ChangeKind.Deleted, new RemoteItemId("r1"));
        (await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(new SyncScope(job, Root), [deleted], null, Stamp.AddHours(3), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await PlanAsync(host, job);

        await RunAllAsync(host);

        File.Exists(Path.Combine(localRoot, "a.txt")).ShouldBeFalse();
        provider.Deletes.ShouldBeEmpty();
        (await KnownAsync(host, job)).ShouldBeEmpty();
        await ObserverStartScanAsync(host, job);
        (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value.ShouldBe(new PlanSummary(0, 0));
    }

    private static async Task ObserverStartScanAsync(DatabaseTestHost host, SyncJobId job)
    {
        var stored = (await host.Services.GetRequiredService<ISyncJobStore>().GetAsync(job, Token)).ShouldBeOfType<Ok<SyncJob, StoreError>>().Value;
        (await host.Services.GetRequiredService<LocalObserver>().ScanAsync(stored, default, Token)).ShouldBeOfType<Ok<Unit, LocalObservationError>>();
    }

    [Fact]
    public async Task prefer_an_executor_registered_by_the_host()
    {
        var scripted = new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(new FakeCloudProvider(10));
            services.AddSingleton<IOperationExecutor>(scripted);
            services.AddSyncEngine();
        });
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);

        await RunAllAsync(host);

        scripted.Executed.Count.ShouldBe(1);
    }

    [Fact]
    public async Task skip_a_queued_operation_when_its_path_is_excluded_before_execution()
    {
        var provider = new FakeCloudProvider(10);
        provider.Contents[new RemoteItemId("r1")] = "hello"u8.ToArray();
        await using var host = CreateHost(provider);
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "excluded/a.txt", 5);
        await PlanAsync(host, job);
        var scopes = host.Services.GetRequiredService<ISyncScopeUpsertStore>();
        await scopes.UpsertAsync(new SyncScope(job, new RemoteItemId("excluded"), new RelativePath("excluded")) { IsExcluded = true }, Token);

        await RunAllAsync(host);

        File.Exists(Path.Combine(localRoot, "excluded", "a.txt")).ShouldBeFalse();
        (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Completed);
        (await KnownAsync(host, job)).ShouldBeEmpty();
    }

    [Fact]
    public async Task wait_for_a_claimed_operation_before_pausing_its_job()
    {
        var executor = new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance));
        await using var host = DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(new FakeCloudProvider(10));
            services.AddSingleton<IOperationExecutor>(executor);
            services.AddSyncEngine();
        });
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);
        var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        await scheduler.PauseJobAsync(job, Token);

        var work = scheduler.RunOnceAsync(Token);
        var deadline = DateTimeOffset.UtcNow.AddSeconds(5);
        while (DateTimeOffset.UtcNow < deadline && (await Operations(host)).Single().Status != OperationStatus.Running)
            await Task.Delay(10, Token);

        try
        {
            (await Operations(host)).ShouldHaveSingleItem().Status.ShouldBe(OperationStatus.Running);
            executor.Executed.ShouldBeEmpty();
        }
        finally
        {
            scheduler.ResumeJob(job);
        }

        (await work).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();
        executor.Executed.ShouldHaveSingleItem();
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = CreateHost(new FakeCloudProvider(10));
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, "r1", "a.txt", 5);
        await PlanAsync(host, job);
        var operation = (await Operations(host)).Single();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IOperationExecutor>().ExecuteAsync(operation, cancelled.Token));
    }

    private DatabaseTestHost CreateHost(FakeCloudProvider provider)
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(provider);
            services.AddSyncEngine();
        });

    private DatabaseTestHost CreateHost(FakeCloudProvider provider, CountingLocalFileSystem disk)
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<ICloudProvider>(provider);
            services.AddSingleton<ILocalFileSystem>(disk);
            services.AddSyncEngine();
        });

    private async Task ScanAsync(DatabaseTestHost host, SyncJobId job)
    {
        var stored = (await host.Services.GetRequiredService<ISyncJobStore>().GetAsync(job, Token)).ShouldBeOfType<Ok<SyncJob, StoreError>>().Value;
        (await host.Services.GetRequiredService<LocalObserver>().ScanAsync(stored, default, Token)).ShouldBeOfType<Ok<Unit, LocalObservationError>>();
    }

    private static DatabaseTestHost CreateOneDriveHost(QueuedGraphHandler graph, TimeProvider time)
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton(time);
            services.AddOneDriveProvider();
            services.RemoveAll<OneDriveAccounts>();
            services.AddSingleton(provider => GraphAccounts(graph, provider.GetRequiredService<OneDriveTelemetry>()));
            services.AddSyncEngine();
            services.Configure<OperationSchedulerOptions>(options => options.RetryBaseDelay = RetryDelay);
        });

    private static OneDriveAccounts GraphAccounts(QueuedGraphHandler graph, OneDriveTelemetry telemetry)
    {
        var client = new HttpClient(graph) { BaseAddress = new Uri("https://graph.test/v1.0/"), Timeout = TransferTimeout };

        return new OneDriveAccounts(holder => new AccountClients(holder, new RootEnumerator(client, telemetry), new ItemTransfer(client, client, TransferTimeout)));
    }

    private static async Task RunOnceAsync(OperationScheduler scheduler, bool expectProcessed)
        => (await scheduler.RunOnceAsync(Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBe(expectProcessed);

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

    private static async Task AddRemoteAsync(DatabaseTestHost host, SyncJobId job, string id, string path, long size)
    {
        var item = new ProviderItem(new RemoteItemId(id), new RelativePath(path), ItemType.File, size, Stamp);
        var saved = await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, Root), [item], CrawlCheckpoint.None, Stamp, Token);
        saved.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private async Task WriteLocalAsync(DatabaseTestHost host, SyncJobId job, string path, string content, DateTimeOffset modified)
    {
        var full = Path.Combine(localRoot, path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        await File.WriteAllTextAsync(full, content, Token);
        File.SetLastWriteTimeUtc(full, modified.UtcDateTime);
        await RecordLocalAsync(host, job, path, content.Length, modified);
    }

    private static async Task RecordLocalAsync(DatabaseTestHost host, SyncJobId job, string path, long size, DateTimeOffset modified)
    {
        var snapshot = new LocalSnapshot(new RelativePath(path), size, modified, null, new ContentFingerprint("fp" + size));
        var recorded = await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job, [snapshot], [], Stamp.AddHours(2), Token);
        recorded.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task CommitKnownAsync(DatabaseTestHost host, SyncJobId job, ItemId item, KnownSnapshot known)
    {
        var store = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        (await store.StageAsync(job, operation, item, known, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await store.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task PlanAsync(DatabaseTestHost host, SyncJobId job)
    {
        var planned = await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token);
        planned.ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value.Queued.ShouldBeGreaterThan(0);
    }

    private static async Task<int> PlanCountAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value.Queued;

    private static async Task ApplyDeltaAsync(DatabaseTestHost host, SyncJobId job, ProviderChange change)
        => (await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(new SyncScope(job, Root), [change], null, Stamp.AddDays(1), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

    // OneDrive keeps its own modified time for an uploaded item, with less precision than the local file's.
    private static string DriveItemJson(string id, string name, long size, DateTimeOffset modified)
        => $$"""{ "id": "{{id}}", "name": "{{name}}", "size": {{size}}, "lastModifiedDateTime": "{{modified:yyyy-MM-ddTHH:mm:ssZ}}" }""";

    private static async Task RunAllAsync(DatabaseTestHost host)
    {
        await using var scheduler = host.Services.GetRequiredService<OperationScheduler>();
        while ((await scheduler.RunOnceAsync(Token)) is Ok<bool, StoreError> { Value: true }) { }
    }

    private static async Task<IReadOnlyList<Operation>> Operations(DatabaseTestHost host)
        => (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

    private static async Task<IReadOnlyList<StoredItem>> Items(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

    private static async Task<IReadOnlyList<KnownEntry>> KnownAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value;
}
