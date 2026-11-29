using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class ItemSnapshotRowsShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 11, 29, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_the_on_disk_flag_in_step_with_each_local_observation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        var item = new ItemEntity { Id = new ItemId(Guid.NewGuid()) };
        var snapshots = new Dictionary<ItemId, ItemSnapshotEntity>();

        ItemSnapshotRows.Observe(context, snapshots, item, SnapshotSource.Local, Observed(3));
        var seen = item.IsOnDisk;
        ItemSnapshotRows.Observe(context, snapshots, item, SnapshotSource.Local, Observed(ILocalObservationStore.DeletedSize));
        var deleted = item.IsOnDisk;
        ItemSnapshotRows.Observe(context, snapshots, item, SnapshotSource.Local, Observed(3));

        seen.ShouldBeTrue();
        deleted.ShouldBeFalse();
        item.IsOnDisk.ShouldBeTrue();
    }

    [Fact]
    public async Task leave_the_on_disk_flag_alone_for_a_remote_observation()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        var item = new ItemEntity { Id = new ItemId(Guid.NewGuid()), IsOnDisk = true };

        ItemSnapshotRows.Observe(context, [], item, SnapshotSource.Remote, Observed(ILocalObservationStore.DeletedSize));

        item.IsOnDisk.ShouldBeTrue();
    }

    private static SnapshotObservation Observed(long size) => new(size, Stamp, Option.None<string>(), Option.None<string>(), Stamp);
}
