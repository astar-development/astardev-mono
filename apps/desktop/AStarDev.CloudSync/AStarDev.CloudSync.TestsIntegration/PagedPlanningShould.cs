using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class PagedPlanningShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId DocsId = new("docs-id");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public async Task plan_the_same_work_page_by_page_as_in_one_page(int pageSize)
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);

        var whole = await PlanAsync(host, job, int.MaxValue);
        var paged = await PlanAsync(host, job, pageSize);

        paged.Work.ShouldBe(whole.Work);
        paged.Conflicts.ShouldBe(whole.Conflicts);
        paged.Forgotten.ShouldBe(whole.Forgotten);
        whole.Work.Count.ShouldBeGreaterThan(3);
        whole.Conflicts.ShouldHaveSingleItem();
        whole.Forgotten.ShouldHaveSingleItem();
        paged.Work.Select(work => work.ItemId).ShouldBeUnique();
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = CreateHost();
        var job = await SeedAsync(host);
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => Planner(host, new RecordingPlanStore(), 1).PlanAsync(job, cancelled.Token));
    }

    private static async Task<Plan> PlanAsync(DatabaseTestHost host, SyncJobId job, int pageSize)
    {
        var store = new RecordingPlanStore();
        (await Planner(host, store, pageSize).PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>();
        var work = store.Batches.SelectMany(batch => batch.Work).Select(planned => new PlannedItem(planned.Operations[0].ItemId, string.Join(",", planned.Operations.Select(operation => $"{operation.Type}:{operation.Priority}")), planned.Target)).OrderBy(item => item.ItemId.Value).ToList();
        var conflicts = store.Batches.SelectMany(batch => batch.Conflicts).Select(planned => new PlannedConflictType(planned.Conflict.ItemId, planned.Conflict.Type)).OrderBy(conflict => conflict.ItemId.Value).ToList();
        var forgotten = store.Batches.SelectMany(batch => batch.Forgotten).OrderBy(id => id.Value).ToList();

        return new Plan(work, conflicts, forgotten);
    }

    private static SyncPlanner Planner(DatabaseTestHost host, IPlanStore planStore, int pageSize)
        => new(
            new PlanInputStores(host.Services.GetRequiredService<ISyncJobStore>(), host.Services.GetRequiredService<ISyncScopeStore>(), host.Services.GetRequiredService<IItemStateStore>(), host.Services.GetRequiredService<IKnownSnapshotStore>(), host.Services.GetRequiredService<IOperationStore>()),
            new PlanOutputs(planStore, host.Services.GetRequiredService<IConflictStore>(), new RecordingConflictEventSink()),
            host.Services.GetRequiredService<TimeProvider>(), NullLogger<SyncPlanner>.Instance, new SyncPlannerOptions(pageSize));

    private static DatabaseTestHost CreateHost()
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSingleton<IOperationExecutor>(new ScriptedOperationExecutor(_ => new Ok<Unit, ProviderError>(Unit.Instance)));
            services.AddSyncEngine();
        });

    private static async Task<SyncJobId> SeedAsync(DatabaseTestHost host)
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", Stamp);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", Path.GetTempPath(), new RemoteItemId("root"), BootstrapMode.Merge, true, Stamp, Stamp);
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, DocsId, new RelativePath("docs")), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        await AddRemoteAsync(host, job.Id, "r-plain", "docs/plain.txt", 5);
        await AddRemoteAsync(host, job.Id, "r-changed", "docs/changed.txt", 7);
        await AddRemoteAsync(host, job.Id, "r-conflict", "docs/conflict.txt", 7);
        await AddRemoteAsync(host, job.Id, "r-moved", "docs/new/moved.txt", 6);
        await AddRemoteAsync(host, job.Id, "r-renamed", "docs/old/renamed.txt", 10);
        await AddRemoteAsync(host, job.Id, "r-ambiguous-1", "docs/x/one.txt", 20);
        await AddRemoteAsync(host, job.Id, "r-ambiguous-2", "docs/x/two.txt", 20);
        await AddRemoteAsync(host, job.Id, "r-deleted", "docs/deleted.txt", 30);
        await AddRemoteAsync(host, job.Id, "r-remote-only", "docs/remote-only.txt", 3);
        await AddRemoteAsync(host, job.Id, "r-busy", "docs/busy.txt", 7);
        var rows = await ItemsAsync(host, job.Id);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/plain.txt"), "docs/plain.txt", 5);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/changed.txt"), "docs/changed.txt", 5);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/conflict.txt"), "docs/conflict.txt", 5);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/new/moved.txt"), "docs/old/moved.txt", 6);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/old/renamed.txt"), "docs/old/renamed.txt", 10);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/x/one.txt"), "docs/x/one.txt", 20);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/x/two.txt"), "docs/x/two.txt", 20);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/busy.txt"), "docs/busy.txt", 5);
        await CommitKnownAsync(host, job.Id, IdOf(rows, "docs/deleted.txt"), "docs/deleted.txt", 30);
        await CommitKnownAsync(host, job.Id, new ItemId(Guid.NewGuid()), "docs/orphan.txt", 8);
        await CommitKnownAsync(host, job.Id, new ItemId(Guid.NewGuid()), "docs/gone.txt", 4);
        await CommitKnownAsync(host, job.Id, new ItemId(Guid.NewGuid()), "stray/kept.txt", 4);
        await RecordLocalAsync(host, job.Id, "docs/plain.txt", 5);
        await RecordLocalAsync(host, job.Id, "docs/changed.txt", 5);
        await RecordLocalAsync(host, job.Id, "docs/conflict.txt", 6);
        await RecordLocalAsync(host, job.Id, "docs/old/moved.txt", 6);
        await RecordLocalAsync(host, job.Id, "docs/new/renamed.txt", 10);
        await RecordLocalAsync(host, job.Id, "docs/y/ambiguous.txt", 20);
        await RecordLocalAsync(host, job.Id, "docs/deleted.txt", 30);
        await RecordDeletedAsync(host, job.Id, "docs/deleted.txt");
        await RecordLocalAsync(host, job.Id, "docs/moved-after-delete/deleted.txt", 30);
        await RecordLocalAsync(host, job.Id, "docs/orphan.txt", 8);
        await RecordLocalAsync(host, job.Id, "docs/new-local.txt", 9);
        await RecordLocalAsync(host, job.Id, "docs/busy.txt", 5);
        await RecordLocalAsync(host, job.Id, "stray/out.txt", 2);
        var operation = new Operation(new OperationId(Guid.NewGuid()), job.Id, IdOf(rows, "docs/busy.txt"), OperationType.DownloadFile, OperationPriority.Background, OperationStatus.Pending, 0, Stamp, null, Stamp, null);
        (await host.Services.GetRequiredService<IOperationStore>().EnqueueAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job.Id;
    }

    private static ItemId IdOf(IReadOnlyList<StoredItem> items, string path) => items.Single(item => item.Path == new RelativePath(path) && item.RemoteItemId.Value.Length > 0).ItemId;

    private static async Task AddRemoteAsync(DatabaseTestHost host, SyncJobId job, string id, string path, long size)
    {
        var item = new ProviderItem(new RemoteItemId(id), new RelativePath(path), ItemType.File, size, Stamp);
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, DocsId, new RelativePath("docs")), [item], CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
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

    private sealed record PlannedItem(ItemId ItemId, string Operations, KnownSnapshot? Target);

    private sealed record PlannedConflictType(ItemId ItemId, ConflictType Type);

    private sealed record Plan(IReadOnlyList<PlannedItem> Work, IReadOnlyList<PlannedConflictType> Conflicts, IReadOnlyList<ItemId> Forgotten);
}
