using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Search;

public sealed class DuplicateRemovalShould : IDisposable
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId Root = new("root");

    private readonly string localRoot = Directory.CreateTempSubdirectory("cloudsync-removal-").FullName;
    private readonly string trashFolder = Directory.CreateTempSubdirectory("cloudsync-trash-").FullName;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        Directory.Delete(localRoot, recursive: true);
        Directory.Delete(trashFolder, recursive: true);
    }

    [Fact]
    public async Task PlanDeleteRemoteAfterTrash()
    {
        await using var host = Create();
        var (job, trashed) = await TrashFirstCopyAsync(host);

        var operation = await WaitForAsync(host, job, async () => (await Operations(host)).FirstOrDefault(operation => operation.ItemId == trashed));

        operation.Type.ShouldBe(OperationType.DeleteRemote);
        File.Exists(Path.Combine(trashFolder, "a.txt")).ShouldBeTrue();
        await host.Services.GetRequiredService<LocalObservationRunner>().StopAsync(job, Token);
    }

    [Fact]
    public async Task RaiseConflictWhenRemoteChanged()
    {
        await using var host = Create();
        var (job, trashed) = await TrashFirstCopyAsync(host, beforePlanning: id => AddRemoteAsync(host, id, "r1", "a.txt", 99, Stamp.AddHours(5)));

        var conflict = await WaitForAsync(host, job, async () => (await host.Services.GetRequiredService<IConflictStore>().ListOpenAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<Conflict>, StoreError>>().Value.FirstOrDefault(conflict => conflict.ItemId == trashed));

        conflict.Type.ShouldBe(ConflictType.KeepDelete);
        (await Operations(host)).ShouldNotContain(operation => operation.ItemId == trashed && operation.Type == OperationType.DeleteRemote);
        await host.Services.GetRequiredService<LocalObservationRunner>().StopAsync(job, Token);
    }

    private DaemonTestHost Create()
        => DaemonTestHost.Create(configureServices: services => services.RemoveAll<IFileTrash>().AddSingleton<IFileTrash>(new MovingTrash(trashFolder)));

    private async Task<(SyncJobId Job, ItemId Trashed)> TrashFirstCopyAsync(DaemonTestHost host, Func<SyncJobId, Task>? beforePlanning = null)
    {
        var account = await host.AddAccountAsync("ada", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, localRoot, Token);
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, Root), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        foreach (var name in new[] { "a.txt", "b.txt" })
        {
            var fullPath = Path.Combine(localRoot, name);
            await File.WriteAllTextAsync(fullPath, "same", Token);
            File.SetLastWriteTimeUtc(fullPath, Stamp.UtcDateTime);
            await AddRemoteAsync(host, job.Id, name == "a.txt" ? "r1" : "r2", name, 4, Stamp);
        }

        var items = (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;
        foreach (var item in items) await CommitKnownAsync(host, job.Id, item.ItemId, new KnownSnapshot(item.Path, 4, Stamp, null, await HashAsync(Path.Combine(localRoot, item.Path.Value))));

        (await host.Services.GetRequiredService<LocalObservationRunner>().StartAsync(job.Id, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        var group = await WaitForAsync(host, job.Id, async () => (await host.Services.GetRequiredService<DuplicateGroupsQuery>().HandleAsync(new GetDuplicateGroups(), Token)).ShouldBeOfType<Ok<DuplicateGroupsView, IpcError>>().Value.Groups.FirstOrDefault(), plan: false);
        var chosen = group.Copies.Single(copy => copy.Path == "a.txt");
        var handler = host.Services.GetRequiredService<RemoveDuplicateCopiesHandler>();
        var removalId = Guid.NewGuid();

        (await handler.HandleAsync(new RemoveDuplicateCopies(removalId, [new DuplicateRemovalGroup(group.AccountId, group.Size, group.Hash, [chosen.ItemId])]), Token)).ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        (await handler.HandleAsync(new GetDuplicateRemoval(removalId), Token)).ShouldBeOfType<Ok<DuplicateRemovalView, IpcError>>().Value.Copies.ShouldHaveSingleItem().Outcome.ShouldBe(DuplicateRemovalOutcome.Removed);
        File.Exists(Path.Combine(localRoot, "a.txt")).ShouldBeFalse();
        // Plan only once the scan has recorded the file gone, as the sync would after the watcher fired.
        await WaitForAsync(host, job.Id, async () => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job.Id, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.FirstOrDefault(item => item.ItemId.Value == chosen.ItemId && item.Local is null), plan: false);
        if (beforePlanning is not null) await beforePlanning(job.Id);

        return (job.Id, new ItemId(chosen.ItemId));
    }

    private static async Task AddRemoteAsync(DaemonTestHost host, SyncJobId job, string id, string path, long size, DateTimeOffset modified)
    {
        var item = new ProviderItem(new RemoteItemId(id), new RelativePath(path), ItemType.File, size, modified);
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, Root), [item], CrawlCheckpoint.None, modified, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task CommitKnownAsync(DaemonTestHost host, SyncJobId job, ItemId item, KnownSnapshot known)
    {
        var store = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operation = new OperationId(Guid.NewGuid());
        (await store.StageAsync(job, operation, item, known, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await store.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task<ContentFingerprint> HashAsync(string fullPath)
        => (await LocalContentHash.ComputeAsync(fullPath, Token)).ShouldBeOfType<Option<ContentFingerprint>.Some>().Value;

    // The watcher records the change a moment after the disk changes, so plan until the expected work shows.
    private static async Task<T> WaitForAsync<T>(DaemonTestHost host, SyncJobId job, Func<Task<T?>> probe, bool plan = true)
        where T : class
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(20);
        while (true)
        {
            if (plan) (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>();
            if (await probe() is { } found) return found;
            if (DateTimeOffset.UtcNow > deadline) throw new TimeoutException("The expected state did not appear.");

            await Task.Delay(50, Token);
        }
    }

    private static async Task<IReadOnlyList<Operation>> Operations(DaemonTestHost host)
        => (await host.Services.GetRequiredService<IOperationStore>().ListAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<Operation>, StoreError>>().Value;

    private sealed class MovingTrash(string folder) : IFileTrash
    {
        public DuplicateRemovalSupport Support => DuplicateRemovalSupport.Available;

        public Task<Result<Unit, TrashFailed>> TrashAsync(string fullPath, CancellationToken cancellationToken)
        {
            File.Move(fullPath, Path.Combine(folder, Path.GetFileName(fullPath)));

            return Task.FromResult<Result<Unit, TrashFailed>>(new Ok<Unit, TrashFailed>(Unit.Instance));
        }
    }
}
