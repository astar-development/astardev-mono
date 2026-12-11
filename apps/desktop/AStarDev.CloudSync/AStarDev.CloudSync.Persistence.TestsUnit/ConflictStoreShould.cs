using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.Persistence.TestsUnit;

public sealed class ConflictStoreShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 11, 0, 0, 0, TimeSpan.Zero);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task remove_a_conflict_so_it_is_no_longer_found_or_listed()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        var job = (await SyncJobStoreShould.AddAccountAndJobAsync(host, BootstrapMode.Merge)).Id;
        var removed = NewConflict(job, ConflictStatus.Open);
        var kept = NewConflict(job, ConflictStatus.Deferred);
        (await Store(host).AddAsync(removed, Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();
        (await Store(host).AddAsync(kept, Token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();

        var result = await Store(host).RemoveAsync(removed.Id, Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
        (await Store(host).GetAsync(removed.Id, Token)).ShouldBeOfType<Fail<Conflict, StoreError>>().Error.Value.ShouldBeOfType<ConflictNotFound>();
        (await Store(host).ListOpenAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<Conflict>, StoreError>>().Value.ShouldHaveSingleItem().Id.ShouldBe(kept.Id);
    }

    [Fact]
    public async Task treat_removing_a_conflict_that_is_already_gone_as_success()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);

        var result = await Store(host).RemoveAsync(new ConflictId(Guid.NewGuid()), Token);

        result.ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    [Fact]
    public async Task honour_cancellation_when_removing()
    {
        await using var host = await PersistenceTestHost.CreateInitialisedAsync(Token);
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(async () => await Store(host).RemoveAsync(new ConflictId(Guid.NewGuid()), source.Token));
    }

    internal static Conflict NewConflict(SyncJobId job, ConflictStatus status)
        => new(new ConflictId(Guid.NewGuid()), job, new ItemId(Guid.NewGuid()), ConflictType.ModifyModify, status, Stamp);

    private static IConflictStore Store(PersistenceTestHost host) => host.Services.GetRequiredService<IConflictStore>();
}
