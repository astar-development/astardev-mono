using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class OperationCountsReuseShould
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task group_the_queue_once_for_every_reader_until_something_is_written()
    {
        var commands = new CommandCounter();
        await using var host = PersistenceTestHost.Create(configureServices: services => services.ConfigureDbContext<CloudSyncDbContext>(options => options.AddInterceptors(commands)));
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var operations = host.Services.GetRequiredService<IOperationStore>();
        var job = await JobAsync(host);
        await operations.EnqueueAsync(Queued(job), Token);
        commands.Reset();

        await operations.CountByJobAndStatusAsync(Token);
        await operations.CountByStatusAsync(Token);
        await operations.CountByJobAndStatusAsync(Token);
        var idle = Pending(await operations.CountByStatusAsync(Token));

        idle.ShouldBe(1);
        commands.Commands.ShouldBe(1);
    }

    [Fact]
    public async Task count_again_straight_after_a_write()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var operations = host.Services.GetRequiredService<IOperationStore>();
        var job = await JobAsync(host);
        Pending(await operations.CountByStatusAsync(Token)).ShouldBe(0);

        await operations.EnqueueAsync(Queued(job), Token);
        var queued = Pending(await operations.CountByStatusAsync(Token));
        await operations.ClaimNextAsync(Now, 1, Token);
        var claimed = Pending(await operations.CountByStatusAsync(Token));

        queued.ShouldBe(1);
        claimed.ShouldBe(0);
    }

    private static int Pending(Result<IReadOnlyDictionary<OperationStatus, int>, StoreError> counts)
        => counts.ShouldBeOfType<Ok<IReadOnlyDictionary<OperationStatus, int>, StoreError>>().Value.GetValueOrDefault(OperationStatus.Pending);

    private static Operation Queued(SyncJobId job)
        => new(new OperationId(Guid.NewGuid()), job, new ItemId(Guid.NewGuid()), OperationType.UploadFile, OperationPriority.Background, OperationStatus.Pending, 0, Now, null, Now);

    private static async Task<SyncJobId> JobAsync(PersistenceTestHost host)
    {
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", Now);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", "/home/ada/OneDrive", new RemoteItemId("root"), BootstrapMode.Merge, true, Now, Now);
        await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token);
        await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token);

        return job.Id;
    }
}
