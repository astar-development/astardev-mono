using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class DatabaseWriteVersionShould
{
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task stand_still_when_a_claim_finds_nothing()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var (writes, inputs) = Versions(host);
        var before = (writes.Version, inputs.Version);

        await host.Services.GetRequiredService<IOperationStore>().ClaimNextAsync(Now, 1, Token);

        (writes.Version, inputs.Version).ShouldBe(before);
    }

    [Fact]
    public async Task move_when_an_operation_is_queued_and_claimed()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var (_, inputs) = Versions(host);
        var operations = host.Services.GetRequiredService<IOperationStore>();
        var before = inputs.Version;

        await operations.EnqueueAsync(Queued(job), Token);
        var queued = inputs.Version;
        await operations.ClaimNextAsync(Now, 1, Token);

        queued.ShouldBeGreaterThan(before);
        inputs.Version.ShouldBeGreaterThan(queued);
    }

    [Fact]
    public async Task move_for_pollers_but_not_for_planning_when_a_delta_page_changes_nothing()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await ScopeAsync(host);
        var (writes, inputs) = Versions(host);
        var before = (Writes: writes.Version, Inputs: inputs.Version);

        (await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(scope, [], new DeltaToken("next"), Now, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        writes.Version.ShouldBeGreaterThan(before.Writes);
        inputs.Version.ShouldBe(before.Inputs);
    }

    [Fact]
    public async Task move_for_planning_when_a_delta_page_changes_an_item()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var scope = await ScopeAsync(host);
        var (_, inputs) = Versions(host);
        var before = inputs.Version;
        var item = new ProviderItem(new RemoteItemId("a"), new RelativePath("a"), ItemType.File, 1, Now);

        await host.Services.GetRequiredService<IItemIndexStore>().ApplyDeltaPageAsync(scope, [new ProviderChange(ChangeKind.Created, item.RemoteItemId, item)], new DeltaToken("next"), Now, Token);

        inputs.Version.ShouldBeGreaterThan(before);
    }

    [Fact]
    public async Task stand_still_when_a_plan_only_repeats_a_waiting_conflict()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = await JobAsync(host);
        var plans = host.Services.GetRequiredService<IPlanStore>();
        var item = new ItemId(Guid.NewGuid());
        await using (var context = await host.Services.GetRequiredService<IDbContextFactory<CloudSyncDbContext>>().CreateDbContextAsync(Token))
        {
            context.Items.Add(new ItemEntity { Id = item, SyncJobId = job, ItemType = ItemType.File, RemoteItemId = new RemoteItemId("a"), LocalPath = new RelativePath("a"), CreatedUtc = Now, UpdatedUtc = Now });
            await context.SaveChangesAsync(Token);
        }

        (await plans.SaveAsync(ConflictBatch(job, item), Token)).ShouldBeOfType<Ok<IReadOnlyList<ConflictId>, StoreError>>().Value.Count.ShouldBe(1);
        var (_, inputs) = Versions(host);
        var before = inputs.Version;

        (await plans.SaveAsync(ConflictBatch(job, item), Token)).ShouldBeOfType<Ok<IReadOnlyList<ConflictId>, StoreError>>().Value.ShouldBeEmpty();

        inputs.Version.ShouldBe(before);
    }

    private static (IDatabaseWrites Writes, IPlanInputVersion Inputs) Versions(PersistenceTestHost host)
        => (host.Services.GetRequiredService<IDatabaseWrites>(), host.Services.GetRequiredService<IPlanInputVersion>());

    private static PlanBatch ConflictBatch(SyncJobId job, ItemId item)
    {
        var conflict = new Conflict(new ConflictId(Guid.NewGuid()), job, item, ConflictType.ModifyModify, ConflictStatus.Open, Now);

        return new PlanBatch(job, [], [], [new PlannedConflict(conflict, new JournalEntry(Guid.NewGuid(), Now, "ConflictDetected", conflict.Id.Value, "{}"))]);
    }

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

    private static async Task<SyncScope> ScopeAsync(PersistenceTestHost host)
    {
        var scope = new SyncScope(await JobAsync(host), new RemoteItemId("root"));
        await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(scope, Token);

        return scope;
    }
}
