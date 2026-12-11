using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class RemoveSettledConflictsShould
{
    private const string PreviousMigration = "20261204203118_AddDuplicateHashIndex";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task delete_resolved_and_ignored_conflicts_and_keep_the_ones_waiting_for_the_user()
    {
        await using var host = PersistenceTestHost.Create();
        Directory.CreateDirectory(Path.GetDirectoryName(host.DatabasePath)!);
        await MigrateToAsync(host, PreviousMigration);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var conflicts = new[] { ConflictStatus.Open, ConflictStatus.Deferred, ConflictStatus.Resolved, ConflictStatus.Ignored }.ToDictionary(status => status, status => ConflictStoreShould.NewConflict(job, status));
        var store = host.Services.GetRequiredService<IConflictStore>();
        foreach (var conflict in conflicts.Values) (await store.AddAsync(conflict, Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();

        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);

        (await store.GetAsync(conflicts[ConflictStatus.Open].Id, Token)).ShouldBeOfType<Ok<Conflict, StoreError>>();
        (await store.GetAsync(conflicts[ConflictStatus.Deferred].Id, Token)).ShouldBeOfType<Ok<Conflict, StoreError>>();
        (await store.GetAsync(conflicts[ConflictStatus.Resolved].Id, Token)).ShouldBeOfType<Fail<Conflict, StoreError>>().Error.Value.ShouldBeOfType<ConflictNotFound>();
        (await store.GetAsync(conflicts[ConflictStatus.Ignored].Id, Token)).ShouldBeOfType<Fail<Conflict, StoreError>>().Error.Value.ShouldBeOfType<ConflictNotFound>();
    }

    private static async Task MigrateToAsync(PersistenceTestHost host, string migration)
    {
        await using var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token);
        await context.GetService<IMigrator>().MigrateAsync(migration, Token);
    }
}
