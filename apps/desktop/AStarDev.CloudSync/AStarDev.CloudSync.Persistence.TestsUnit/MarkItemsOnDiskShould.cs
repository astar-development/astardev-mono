using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class MarkItemsOnDiskShould
{
    private const string PreviousMigration = "20261129135832_IndexKnownSnapshotsByJobAndPath";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task mark_existing_files_on_disk_from_their_local_snapshot_so_rename_candidates_stay_the_same()
    {
        await using var host = PersistenceTestHost.Create();
        Directory.CreateDirectory(Path.GetDirectoryName(host.DatabasePath)!);
        await MigrateToAsync(host, PreviousMigration);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var present = await AddFileAsync(host, job, string.Empty, "present.txt", 3, false);
        await AddFileAsync(host, job, string.Empty, "deleted.txt", ILocalObservationStore.DeletedSize, false);
        var deletedKnown = await AddFileAsync(host, job, "remote-a", "deleted-known.txt", ILocalObservationStore.DeletedSize, true);
        var unseenKnown = await AddFileAsync(host, job, "remote-b", "unseen-known.txt", null, true);
        await AddFileAsync(host, job, "remote-c", "present-known.txt", 4, true);

        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var listed = await host.Services.GetRequiredService<IItemStateStore>().ListRenameCandidatesAsync(job, Token);

        listed.ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value.Select(item => item.ItemId).ShouldBe([present, deletedKnown, unseenKnown], ignoreOrder: true);
    }

    private static async Task<ItemId> AddFileAsync(PersistenceTestHost host, SyncJobId jobId, string remoteId, string path, long? localSize, bool known)
    {
        var id = Guid.NewGuid();
        var row = Text(id);
        var jobRow = Text(jobId.Value);
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await context.Database.ExecuteSqlAsync($"INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, CreatedUtc, UpdatedUtc) VALUES ({row}, {jobRow}, 'File', {remoteId}, {path}, 0, 0)", Token);
        if (localSize is { } size) await context.Database.ExecuteSqlAsync($"INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, ObservedUtc, SnapshotSource) VALUES ({Text(Guid.NewGuid())}, {row}, {size}, 0, 0, 'Local')", Token);
        if (known) await context.Database.ExecuteSqlAsync($"INSERT INTO KnownSnapshots (ItemId, SyncJobId, Path, Size, ModifiedUtc) VALUES ({row}, {jobRow}, {path}, 4, 0)", Token);

        return new ItemId(id);
    }

    private static string Text(Guid id) => id.ToString().ToUpperInvariant();

    private static async Task MigrateToAsync(PersistenceTestHost host, string migration)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await context.GetService<IMigrator>().MigrateAsync(migration, Token);
    }
}
