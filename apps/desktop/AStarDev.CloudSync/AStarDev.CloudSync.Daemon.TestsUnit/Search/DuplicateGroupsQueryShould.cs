using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Search;

public sealed class DuplicateGroupsQueryShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadNoFileContent()
    {
        await using var host = DaemonTestHost.Create();
        var account = await host.AddAccountAsync("ada", AccountStatus.Connected, Token);
        var root = Path.Combine(Path.GetTempPath(), $"cloudsync-missing-{Guid.NewGuid():N}");
        var job = await host.AddJobAsync(account, root, Token);
        var hash = new ContentFingerprint("stored-hash");
        await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(
            job.Id,
            [new LocalSnapshot(new RelativePath("a.jpg"), 10, DateTimeOffset.UnixEpoch, null, hash), new LocalSnapshot(new RelativePath("b/a.jpg"), 10, DateTimeOffset.UnixEpoch, null, hash)],
            [],
            DateTimeOffset.UnixEpoch,
            Token);

        var view = (await host.Services.GetRequiredService<DuplicateGroupsQuery>().HandleAsync(new GetDuplicateGroups(), Token)).ShouldBeOfType<Ok<DuplicateGroupsView, IpcError>>().Value;

        Directory.Exists(root).ShouldBeFalse();
        var group = view.Groups.ShouldHaveSingleItem();
        (group.Hash, group.CopyCount, group.WastedBytes).ShouldBe(("stored-hash", 2, 10L));
        group.Copies.Select(copy => copy.LocalPath).ShouldBe([Path.Combine(root, "a.jpg"), Path.Combine(root, "b/a.jpg")]);
    }

    [Fact]
    public async Task RefuseInRecoveryMode()
    {
        var store = new StubStore();
        var query = new DuplicateGroupsQuery(store, new StubDatabaseState(DatabaseMode.Recovery));

        var groups = await query.HandleAsync(new GetDuplicateGroups(), Token);
        var copies = await query.HandleAsync(new GetDuplicateCopies(Guid.NewGuid(), 1, "hash"), Token);

        groups.ShouldBeOfType<Fail<DuplicateGroupsView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>();
        copies.ShouldBeOfType<Fail<DuplicateCopiesView, IpcError>>().Error.Value.ShouldBeOfType<HandlerFailed>();
        store.Asked.ShouldBeFalse();
    }

    private sealed class StubDatabaseState(DatabaseMode mode) : IDatabaseState
    {
        public DatabaseMode Mode => mode;

        public string? RecoveryReason => "corrupt";
    }

    private sealed class StubStore : IDuplicateStore
    {
        public bool Asked { get; private set; }

        public Task<Result<DuplicateGroupsPage, StoreError>> ListGroupsAsync(DuplicateCriteria criteria, CancellationToken cancellationToken)
        {
            Asked = true;

            return Task.FromResult<Result<DuplicateGroupsPage, StoreError>>(new Ok<DuplicateGroupsPage, StoreError>(new DuplicateGroupsPage(0, 0, 0, [])));
        }

        public Task<Result<Page<DuplicateCopy>, StoreError>> ListCopiesAsync(DuplicateGroupKey key, int skip, int take, CancellationToken cancellationToken)
        {
            Asked = true;

            return Task.FromResult<Result<Page<DuplicateCopy>, StoreError>>(new Ok<Page<DuplicateCopy>, StoreError>(new Page<DuplicateCopy>(0, [])));
        }
    }
}
