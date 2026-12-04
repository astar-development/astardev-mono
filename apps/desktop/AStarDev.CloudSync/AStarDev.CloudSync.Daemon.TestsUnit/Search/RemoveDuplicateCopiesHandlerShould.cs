using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Search;

public sealed class RemoveDuplicateCopiesHandlerShould : IDisposable
{
    private readonly string root = Directory.CreateTempSubdirectory("cloudsync-duplicates-").FullName;
    private readonly RecordingTrash trash = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => Directory.Delete(root, recursive: true);

    [Fact]
    public async Task RefuseRemovingEveryCopy()
    {
        await using var host = Create();
        var group = (await SeedAsync(host, ("a.txt", "same"), ("b.txt", "same"))).ShouldHaveSingleItem();

        var removal = await RemoveAsync(host, Choose(group, group.Copies));

        removal.Copies.Select(copy => copy.Outcome).ShouldBe([DuplicateRemovalOutcome.EveryCopyChosen, DuplicateRemovalOutcome.EveryCopyChosen]);
        trash.Trashed.ShouldBeEmpty();
        File.Exists(Path.Combine(root, "a.txt")).ShouldBeTrue();
        File.Exists(Path.Combine(root, "b.txt")).ShouldBeTrue();
    }

    [Fact]
    public async Task RemoveNothingWhenAKeptCopyChanged()
    {
        await using var host = Create();
        var group = (await SeedAsync(host, ("a.txt", "same"), ("b.txt", "same"))).ShouldHaveSingleItem();
        await File.WriteAllTextAsync(Path.Combine(root, "b.txt"), "edit", Token);

        var removal = await RemoveAsync(host, Choose(group, [group.Copies[0]]));

        removal.Copies.ShouldHaveSingleItem().Outcome.ShouldBe(DuplicateRemovalOutcome.GroupChanged);
        trash.Trashed.ShouldBeEmpty();
        File.Exists(Path.Combine(root, "a.txt")).ShouldBeTrue();
    }

    [Fact]
    public async Task RemoveNothingWhenAChosenCopyChanged()
    {
        await using var host = Create();
        var group = (await SeedAsync(host, ("a.txt", "same"), ("b.txt", "same"))).ShouldHaveSingleItem();
        await File.WriteAllTextAsync(Path.Combine(root, "a.txt"), "edit", Token);

        var removal = await RemoveAsync(host, Choose(group, [group.Copies[0]]));

        removal.Copies.ShouldHaveSingleItem().Outcome.ShouldBe(DuplicateRemovalOutcome.GroupChanged);
        trash.Trashed.ShouldBeEmpty();
    }

    [Fact]
    public async Task ContinueAfterAFailure()
    {
        await using var host = Create();
        var groups = await SeedAsync(host, ("a.txt", "one"), ("b.txt", "one"), ("c.txt", "second"), ("d.txt", "second"));
        trash.Refuse.Add(Path.Combine(root, "a.txt"));

        var removal = await RemoveAsync(host, [.. groups.Select(group => Choose(group, [group.Copies[0]]).Single())]);

        removal.Copies.Select(copy => (copy.Path, copy.Outcome)).OrderBy(copy => copy.Path).ShouldBe([("a.txt", DuplicateRemovalOutcome.TrashFailed), ("c.txt", DuplicateRemovalOutcome.Removed)]);
        removal.Copies.Single(copy => copy.Path == "a.txt").Detail.ShouldBe("refused");
        File.Exists(Path.Combine(root, "a.txt")).ShouldBeTrue();
        File.Exists(Path.Combine(root, "c.txt")).ShouldBeFalse();
    }

    [Fact]
    public async Task RecordAnAuditEntryPerFile()
    {
        await using var host = Create();
        var group = (await SeedAsync(host, ("a.txt", "same"), ("b.txt", "same"), ("c.txt", "same"))).ShouldHaveSingleItem();

        var removal = await RemoveAsync(host, Choose(group, [group.Copies[0], group.Copies[1]]));

        removal.Copies.Select(copy => copy.Outcome).ShouldBe([DuplicateRemovalOutcome.Removed, DuplicateRemovalOutcome.Removed]);
        foreach (var copy in group.Copies.Take(2))
        {
            var entries = (await host.Services.GetRequiredService<IEventJournal>().ListAsync(copy.ItemId, Token)).ShouldBeOfType<Ok<IReadOnlyList<JournalEntry>, StoreError>>().Value;
            entries.ShouldHaveSingleItem().EventType.ShouldBe("DuplicateCopyRemoved");
        }

        (await host.Services.GetRequiredService<IEventJournal>().ListAsync(group.Copies[2].ItemId, Token)).ShouldBeOfType<Ok<IReadOnlyList<JournalEntry>, StoreError>>().Value.ShouldBeEmpty();
    }

    [Fact]
    public async Task RefuseInRecoveryMode()
    {
        await using var host = Create(services => services.RemoveAll<IDatabaseState>().AddSingleton<IDatabaseState>(new RecoveryState()));
        var handler = host.Services.GetRequiredService<RemoveDuplicateCopiesHandler>();

        var result = await handler.HandleAsync(new RemoveDuplicateCopies(Guid.NewGuid(), [new DuplicateRemovalGroup(Guid.NewGuid(), 4, "hash", [Guid.NewGuid()])]), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
        trash.Trashed.ShouldBeEmpty();
    }

    [Fact]
    public async Task RejectARequestNamingNoCopy()
    {
        await using var host = Create();
        var handler = host.Services.GetRequiredService<RemoveDuplicateCopiesHandler>();

        var result = await handler.HandleAsync(new RemoveDuplicateCopies(Guid.NewGuid(), [new DuplicateRemovalGroup(Guid.NewGuid(), 4, "hash", [])]), Token);

        result.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.ValidationError);
    }

    [Fact]
    public async Task ReportTheTrashSupport()
    {
        await using var host = Create();
        trash.Support = DuplicateRemovalSupport.TrashToolMissing;
        var handler = host.Services.GetRequiredService<RemoveDuplicateCopiesHandler>();

        var support = await handler.HandleAsync(new GetDuplicateRemovalSupport(), Token);
        var removal = await handler.HandleAsync(new RemoveDuplicateCopies(Guid.NewGuid(), [new DuplicateRemovalGroup(Guid.NewGuid(), 4, "hash", [Guid.NewGuid()])]), Token);

        support.ShouldBeOfType<Ok<DuplicateRemovalSupportView, IpcError>>().Value.Support.ShouldBe(DuplicateRemovalSupport.TrashToolMissing);
        removal.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Rejected);
    }

    private DaemonTestHost Create(Action<IServiceCollection>? configure = null)
        => DaemonTestHost.Create(configureServices: services =>
        {
            services.RemoveAll<IFileTrash>().AddSingleton<IFileTrash>(trash);
            configure?.Invoke(services);
        });

    private async Task<IReadOnlyList<DuplicateGroupView>> SeedAsync(DaemonTestHost host, params (string Path, string Content)[] files)
    {
        var account = await host.AddAccountAsync("ada", AccountStatus.Connected, Token);
        var job = await host.AddJobAsync(account, root, Token);
        var snapshots = new List<LocalSnapshot>();
        foreach (var (path, content) in files)
        {
            var fullPath = Path.Combine(root, path);
            await File.WriteAllTextAsync(fullPath, content, Token);
            var hash = (await LocalContentHash.ComputeAsync(fullPath, Token)).ShouldBeOfType<Option<ContentFingerprint>.Some>().Value;
            snapshots.Add(new LocalSnapshot(new RelativePath(path), content.Length, DateTimeOffset.UnixEpoch, null, hash));
        }

        await host.Services.GetRequiredService<ILocalObservationStore>().RecordAsync(job.Id, snapshots, [], DateTimeOffset.UnixEpoch, Token);

        return (await host.Services.GetRequiredService<DuplicateGroupsQuery>().HandleAsync(new GetDuplicateGroups(), Token)).ShouldBeOfType<Ok<DuplicateGroupsView, IpcError>>().Value.Groups;
    }

    private static DuplicateRemovalGroup[] Choose(DuplicateGroupView group, IEnumerable<DuplicateCopyView> copies)
        => [new DuplicateRemovalGroup(group.AccountId, group.Size, group.Hash, [.. copies.Select(copy => copy.ItemId)])];

    private static async Task<DuplicateRemovalView> RemoveAsync(DaemonTestHost host, IReadOnlyList<DuplicateRemovalGroup> groups)
    {
        var handler = host.Services.GetRequiredService<RemoveDuplicateCopiesHandler>();
        var removalId = Guid.NewGuid();

        (await handler.HandleAsync(new RemoveDuplicateCopies(removalId, groups), Token)).ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);

        return (await handler.HandleAsync(new GetDuplicateRemoval(removalId), Token)).ShouldBeOfType<Ok<DuplicateRemovalView, IpcError>>().Value;
    }

    private sealed class RecordingTrash : IFileTrash
    {
        public List<string> Trashed { get; } = [];

        public HashSet<string> Refuse { get; } = [];

        public DuplicateRemovalSupport Support { get; set; } = DuplicateRemovalSupport.Available;

        public Task<Result<Unit, TrashFailed>> TrashAsync(string fullPath, CancellationToken cancellationToken)
        {
            if (Refuse.Contains(fullPath)) return Task.FromResult<Result<Unit, TrashFailed>>(new Fail<Unit, TrashFailed>(new TrashFailed("refused")));

            File.Delete(fullPath);
            Trashed.Add(fullPath);

            return Task.FromResult<Result<Unit, TrashFailed>>(new Ok<Unit, TrashFailed>(Unit.Instance));
        }
    }

    private sealed class RecoveryState : IDatabaseState
    {
        public DatabaseMode Mode => DatabaseMode.Recovery;

        public string? RecoveryReason => "corrupt";
    }
}
