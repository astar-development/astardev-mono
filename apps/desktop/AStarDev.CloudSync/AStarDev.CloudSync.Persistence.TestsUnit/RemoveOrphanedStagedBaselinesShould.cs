using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class RemoveOrphanedStagedBaselinesShould
{
    private const string PreviousMigration = "20261227181225_DropClassification";

    private static readonly DateTimeOffset Start = new(2026, 12, 27, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task delete_only_the_staged_baselines_whose_operation_is_gone()
    {
        await using var host = PersistenceTestHost.Create();
        Directory.CreateDirectory(Path.GetDirectoryName(host.DatabasePath)!);
        await MigrateToAsync(host, PreviousMigration);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var baselines = host.Services.GetRequiredService<IKnownSnapshotStore>();
        var operations = Enum.GetValues<OperationStatus>()
            .Select(status => new Operation(new OperationId(Guid.NewGuid()), job, new ItemId(Guid.NewGuid()), OperationType.UploadFile, OperationPriority.Background, status, 0, Start, null, Start)).ToList();
        foreach (var operation in operations)
        {
            (await host.Services.GetRequiredService<IOperationStore>().EnqueueAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
            await StageAsync(baselines, job, operation.Id, operation.ItemId);
        }

        var known = new ItemId(Guid.NewGuid());
        var committed = new OperationId(Guid.NewGuid());
        await StageAsync(baselines, job, committed, known);
        (await baselines.CommitAsync(committed, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        await StageAsync(baselines, job, new OperationId(Guid.NewGuid()), known);
        await StageAsync(baselines, job, new OperationId(Guid.NewGuid()), new ItemId(Guid.NewGuid()));

        (await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token)).ShouldBeOfType<Ok<Unit, DatabaseError>>();

        await using var context = await ContextAsync(host);
        var expected = operations.Select(operation => operation.Id).ToList();
        (await context.StagedKnownSnapshots.Select(row => row.OperationId).ToListAsync(Token)).ShouldBe(expected, ignoreOrder: true);
        (await context.Operations.Select(row => row.Id).ToListAsync(Token)).ShouldBe(expected, ignoreOrder: true);
        (await context.KnownSnapshots.Select(row => row.ItemId).ToListAsync(Token)).ShouldBe([known]);
    }

    [Fact]
    public async Task drop_the_duplicate_job_index_and_bring_it_back_when_reverted()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        (await BaselineIndexesAsync(host)).ShouldBe(["IX_KnownSnapshots_SyncJobId_Path"]);

        await MigrateToAsync(host, PreviousMigration);

        (await BaselineIndexesAsync(host)).ShouldBe(["IX_KnownSnapshots_SyncJobId", "IX_KnownSnapshots_SyncJobId_Path"]);
    }

    [Fact]
    public async Task leave_the_model_and_the_migrations_in_step()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        await using var context = await ContextAsync(host);

        context.Database.HasPendingModelChanges().ShouldBeFalse();
    }

    private static async Task StageAsync(IKnownSnapshotStore baselines, SyncJobId job, OperationId operation, ItemId item)
        => (await baselines.StageAsync(job, operation, item, new KnownSnapshot(new RelativePath($"{item.Value}.txt"), 10, Start, null, null), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

    private static async Task<List<string>> BaselineIndexesAsync(PersistenceTestHost host)
    {
        await using var context = await ContextAsync(host);

        return await context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'index' AND tbl_name = 'KnownSnapshots' AND name LIKE 'IX%' ORDER BY name").ToListAsync(Token);
    }

    private static async Task MigrateToAsync(PersistenceTestHost host, string migration)
    {
        await using var context = await ContextAsync(host);
        await context.GetService<IMigrator>().MigrateAsync(migration, Token);
    }

    private static Task<CloudSyncDbContext> ContextAsync(PersistenceTestHost host)
        => host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
}
