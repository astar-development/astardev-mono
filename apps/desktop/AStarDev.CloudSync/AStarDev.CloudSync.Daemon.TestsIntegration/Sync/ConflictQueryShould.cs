using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Sync;

public sealed class ConflictQueryShould : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 22, 8, 0, 0, TimeSpan.Zero);

    private readonly string localRoot = Directory.CreateTempSubdirectory("cloudsync-conflicts-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(localRoot, recursive: true);

    [Fact]
    public async Task list_open_conflicts()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var store = host.Services.GetRequiredService<IConflictStore>();
        var older = new Conflict(new ConflictId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), ConflictType.ModifyModify, ConflictStatus.Open, Stamp);
        var newer = new Conflict(new ConflictId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), ConflictType.KeepDelete, ConflictStatus.Open, Stamp.AddMinutes(5));
        var resolved = new Conflict(new ConflictId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), ConflictType.RenameRename, ConflictStatus.Resolved, Stamp.AddMinutes(1));
        await store.AddAsync(newer, Token);
        await store.AddAsync(resolved, Token);
        await store.AddAsync(older, Token);
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);

        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        var view = (await client.QueryAsync(new GetConflicts(job.Id.Value), Token)).ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value;
        await host.StopAsync(Token);

        view.Conflicts.ShouldBe(
        [
            new ConflictView(older.Id.Value, job.Id.Value, older.ItemId.Value, "ModifyModify", Stamp, "Open", string.Empty, null, null),
            new ConflictView(newer.Id.Value, job.Id.Value, newer.ItemId.Value, "KeepDelete", Stamp.AddMinutes(5), "Open", string.Empty, null, null)
        ]);
    }

    [Fact]
    public async Task list_one_page_of_the_conflicts_oldest_first_with_how_many_the_job_has()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var store = host.Services.GetRequiredService<IConflictStore>();
        var conflicts = Enumerable.Range(0, 3).Select(minutes => new Conflict(new ConflictId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), ConflictType.ModifyModify, ConflictStatus.Open, Stamp.AddMinutes(minutes))).ToList();
        foreach (var conflict in conflicts)
            await store.AddAsync(conflict, Token);

        var result = await host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(job.Id.Value, 1, 1), Token);

        var page = result.ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value;
        page.Total.ShouldBe(3);
        page.Conflicts.ShouldHaveSingleItem().ConflictId.ShouldBe(conflicts[1].Id.Value);
    }

    [Fact]
    public async Task list_a_deferred_conflict_with_its_status()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var deferred = new Conflict(new ConflictId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), ConflictType.ModifyModify, ConflictStatus.Deferred, Stamp);
        await host.Services.GetRequiredService<IConflictStore>().AddAsync(deferred, Token);

        var result = await host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(job.Id.Value), Token);

        result.ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value.Conflicts.ShouldHaveSingleItem().Status.ShouldBe("Deferred");
    }

    [Fact]
    public async Task describe_the_item_path_and_both_sides()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var conflict = await SeedConflictingItemAsync(host, job);

        var result = await host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(job.Id.Value), Token);

        var view = result.ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value.Conflicts.ShouldHaveSingleItem();
        view.ConflictId.ShouldBe(conflict.Id.Value);
        view.Status.ShouldBe("Open");
        view.Path.ShouldBe("Reports/a.txt");
        view.Local.ShouldBe(new ConflictSideView("Reports/a.txt", Stamp.AddHours(1), 20));
        view.Remote.ShouldBe(new ConflictSideView("Reports/a.txt", Stamp, 10));
    }

    [Fact]
    public async Task describe_both_sides_of_items_merged_from_separate_rows()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var scope = new SyncScope(job.Id, new RemoteItemId("root"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);
        ProviderItem[] remote = [new(new RemoteItemId("r1"), new RelativePath("both.txt"), ItemType.File, 10, Stamp), new(new RemoteItemId("r2"), new RelativePath("old.txt"), ItemType.File, 30, Stamp)];
        await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, remote, CrawlCheckpoint.None, Stamp, Token);
        var rows = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;
        var both = rows.Single(row => row.Path.Value == "both.txt").ItemId;
        var moved = rows.Single(row => row.Path.Value == "old.txt").ItemId;
        var known = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        await known.StageAsync(job.Id, operation, moved, new KnownSnapshot(new RelativePath("old.txt"), 30, Stamp, null, new ContentFingerprint("fp30")), Token);
        await known.CommitAsync(operation, Token);
        var observations = host.Services.GetRequiredService<ILocalObservationStore>();
        await observations.RecordAsync(job.Id, [new LocalSnapshot(new RelativePath("old.txt"), 30, Stamp, null, new ContentFingerprint("fp30"))], [], Stamp, Token);
        await observations.RecordAsync(
            job.Id,
            [new LocalSnapshot(new RelativePath("both.txt"), 20, Stamp, null, new ContentFingerprint("fp20")), new LocalSnapshot(new RelativePath("new.txt"), 30, Stamp, null, new ContentFingerprint("fp30"))],
            [new RelativePath("old.txt")],
            Stamp.AddHours(1),
            Token);
        var conflicts = host.Services.GetRequiredService<IConflictStore>();
        await conflicts.AddAsync(new Conflict(new ConflictId(Guid.NewGuid()), job.Id, both, ConflictType.CreateCreate, ConflictStatus.Open, Stamp), Token);
        await conflicts.AddAsync(new Conflict(new ConflictId(Guid.NewGuid()), job.Id, moved, ConflictType.RenameRename, ConflictStatus.Open, Stamp.AddMinutes(1)), Token);

        var result = await host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(job.Id.Value), Token);

        var views = result.ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value.Conflicts;
        views.Select(view => (view.Path, view.Local, view.Remote)).ShouldBe(
        [
            ("both.txt", new ConflictSideView("both.txt", Stamp, 20), new ConflictSideView("both.txt", Stamp, 10)),
            ("old.txt", new ConflictSideView("new.txt", Stamp, 30), new ConflictSideView("old.txt", Stamp, 30))
        ]);
    }

    [Fact]
    public async Task describe_a_page_of_conflicts_without_reading_the_whole_job()
    {
        WholeJobCountingItemStateStore? items = null;
        await using var host = DaemonTestHost.Create(configureServices: services =>
        {
            services.RemoveAll<ICloudProvider>().AddSingleton<ICloudProvider>(new StubCloudProvider());
            var stored = services.Single(service => service.ServiceType == typeof(IItemStateStore));
            services.Remove(stored);
            services.AddSingleton<IItemStateStore>(provider => items = new WholeJobCountingItemStateStore((IItemStateStore)ActivatorUtilities.CreateInstance(provider, stored.ImplementationType!)));
        });
        var job = await NewJobAsync(host);
        var conflict = await SeedConflictingItemAsync(host, job);
        var before = items!.WholeJobReads;

        await host.Services.GetRequiredService<ConflictViewFactory>().CreateAsync(job.Id, [conflict], Token);

        items.WholeJobReads.ShouldBe(before);
    }

    [Fact]
    public async Task describe_a_deleted_side_as_absent()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var known = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var item = new ItemId(Guid.NewGuid());
        var operation = new OperationId(Guid.NewGuid());
        await known.StageAsync(job.Id, operation, item, new KnownSnapshot(new RelativePath("gone.txt"), 5, Stamp, null, null), Token);
        await known.CommitAsync(operation, Token);
        await host.Services.GetRequiredService<IConflictStore>().AddAsync(new Conflict(new ConflictId(Guid.NewGuid()), job.Id, item, ConflictType.KeepDelete, ConflictStatus.Open, Stamp), Token);

        var result = await host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(job.Id.Value), Token);

        var view = result.ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value.Conflicts.ShouldHaveSingleItem();
        view.Path.ShouldBe("gone.txt");
        view.Local.ShouldBeNull();
        view.Remote.ShouldBeNull();
    }

    [Fact]
    public async Task publish_conflict_detected_with_the_path_and_sides()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var conflict = await SeedConflictingItemAsync(host, job);
        var detected = new TaskCompletionSource<ConflictDetected>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);
        client.OnEvent<ConflictDetected>(@event => detected.TrySetResult(@event));

        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        (await client.SubscribeAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        await host.Services.GetRequiredService<IConflictEventSink>().DetectedAsync(conflict, Token);
        var detectedEvent = await detected.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        await host.StopAsync(Token);

        detectedEvent.Conflict.Path.ShouldBe("Reports/a.txt");
        detectedEvent.Conflict.Local.ShouldBe(new ConflictSideView("Reports/a.txt", Stamp.AddHours(1), 20));
        detectedEvent.Conflict.Remote.ShouldBe(new ConflictSideView("Reports/a.txt", Stamp, 10));
    }

    [Fact]
    public async Task list_nothing_for_an_unknown_job()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        await host.InitialiseDatabaseAsync(Token);

        var result = await host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(Guid.NewGuid()), Token);

        result.ShouldBeOfType<Ok<ConflictsView, IpcError>>().Value.Conflicts.ShouldBeEmpty();
    }

    [Fact]
    public async Task publish_conflict_detected_and_conflict_resolved_to_a_subscriber()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        var job = await NewJobAsync(host);
        var conflict = new Conflict(new ConflictId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), ConflictType.CreateCreate, ConflictStatus.Open, Stamp);
        var detected = new TaskCompletionSource<ConflictDetected>(TaskCreationOptions.RunContinuationsAsynchronously);
        var resolved = new TaskCompletionSource<ConflictResolved>(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var client = UnixSocketIpc.CreateClient(host.SocketPath);
        client.OnEvent<ConflictDetected>(@event => detected.TrySetResult(@event));
        client.OnEvent<ConflictResolved>(@event => resolved.TrySetResult(@event));

        await host.StartAsync(Token);
        (await client.ConnectAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        (await client.SubscribeAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
        var sink = host.Services.GetRequiredService<IConflictEventSink>();
        await sink.DetectedAsync(conflict, Token);
        await sink.ResolvedAsync(conflict with { Status = ConflictStatus.Resolved }, "KeepLocal", Stamp.AddMinutes(2), Token);
        var detectedEvent = await detected.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        var resolvedEvent = await resolved.Task.WaitAsync(TimeSpan.FromSeconds(10), Token);
        await host.StopAsync(Token);

        detectedEvent.Conflict.ShouldBe(new ConflictView(conflict.Id.Value, job.Id.Value, conflict.ItemId.Value, "CreateCreate", Stamp, "Open", string.Empty, null, null));
        resolvedEvent.ShouldBe(new ConflictResolved(conflict.Id.Value, job.Id.Value, conflict.ItemId.Value, "KeepLocal", Stamp.AddMinutes(2)));
    }

    [Fact]
    public async Task register_the_ipc_sink_for_conflict_events()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());

        host.Services.GetRequiredService<IConflictEventSink>().ShouldBeOfType<IpcConflictEventSink>();
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<ConflictsQuery>().HandleAsync(new GetConflicts(Guid.NewGuid()), cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_reading_the_item_state()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var conflict = new Conflict(new ConflictId(Guid.NewGuid()), new SyncJobId(Guid.NewGuid()), new ItemId(Guid.NewGuid()), ConflictType.CreateCreate, ConflictStatus.Open, Stamp);

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<CanonicalStateReader>().ReadAsync(conflict.SyncJobId, cancelled.Token));
        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<ConflictViewFactory>().CreateAsync(conflict.SyncJobId, [conflict], cancelled.Token));
    }

    [Fact]
    public async Task honour_cancellation_when_publishing_an_event()
    {
        await using var host = DaemonTestHost.CreateWith(new StubCloudProvider());
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        var conflict = new Conflict(new ConflictId(Guid.NewGuid()), new SyncJobId(Guid.NewGuid()), new ItemId(Guid.NewGuid()), ConflictType.CreateCreate, ConflictStatus.Open, Stamp);

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IConflictEventSink>().DetectedAsync(conflict, cancelled.Token));
    }

    private static async Task<Conflict> SeedConflictingItemAsync(DaemonTestHost host, SyncJob job)
    {
        var scope = new SyncScope(job.Id, new RemoteItemId("root"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);
        var remote = new ProviderItem(new RemoteItemId("r1"), new RelativePath("Reports/a.txt"), ItemType.File, 10, Stamp);
        await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(scope, [remote], CrawlCheckpoint.None, Stamp, Token);
        var local = new LocalSnapshot(new RelativePath("Reports/a.txt"), 20, Stamp.AddHours(1), null, new ContentFingerprint("fp20"));
        await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job.Id, [local], [], Stamp.AddHours(2), Token);
        var item = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Single().ItemId;
        var known = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        await known.StageAsync(job.Id, operation, item, new KnownSnapshot(new RelativePath("Reports/a.txt"), 5, Stamp.AddDays(-1), null, null), Token);
        await known.CommitAsync(operation, Token);
        var conflict = new Conflict(new ConflictId(Guid.NewGuid()), job.Id, item, ConflictType.ModifyModify, ConflictStatus.Open, Stamp);
        await host.Services.GetRequiredService<IConflictStore>().AddAsync(conflict, Token);

        return conflict;
    }

    private async Task<SyncJob> NewJobAsync(DaemonTestHost host)
    {
        var account = await host.AddAccountAsync("id", AccountStatus.Connected, Token);

        return await host.AddJobAsync(account, localRoot, Token, enabled: false);
    }
}
