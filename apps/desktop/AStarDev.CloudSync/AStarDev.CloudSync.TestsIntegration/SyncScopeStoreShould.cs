using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class SyncScopeStoreShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task keep_scopes_across_a_restart()
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", new DateTimeOffset(2026, 11, 21, 0, 0, 0, TimeSpan.Zero));
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", "/home/ada/OneDrive", new RemoteItemId("root"), BootstrapMode.Download, true, account.CreatedUtc, account.CreatedUtc);
        var documents = new SyncScope(job.Id, new RemoteItemId("documents"));
        var notes = new SyncScope(job.Id, new RemoteItemId("notes"));
        await using var host = DatabaseTestHost.Create();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(documents, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(notes, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        await host.RestartAsync();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var jobs = await host.Services.GetRequiredService<ISyncJobStore>().ListAsync(Token);
        var scopes = await host.Services.GetRequiredService<ISyncScopeStore>().ListAsync(job.Id, Token);

        jobs.ShouldBeOfType<Ok<IReadOnlyList<SyncJob>, StoreError>>().Value.ShouldBe([job]);
        scopes.ShouldBeOfType<Ok<IReadOnlyList<SyncScope>, StoreError>>().Value.ShouldBe([documents, notes]);
    }
}
