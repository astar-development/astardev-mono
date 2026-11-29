using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Finds the provider and the item state behind operations, so a query can describe them to the user.</summary>
internal sealed class OperationLookup(ISyncJobStore jobs, IAccountStore accounts, CanonicalStateReader states)
{
    /// <summary>Maps each job to the provider type of its account. A job whose account is gone is left out.</summary>
    /// <returns>The provider of every known job, or the first store failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<IReadOnlyDictionary<SyncJobId, string>, StoreError>> ProvidersAsync(CancellationToken cancellationToken)
        => jobs.ListAsync(cancellationToken)
            .BindAsync(allJobs => accounts.ListAsync(cancellationToken)
                .MapAsync(allAccounts => ProvidersOf(allJobs, allAccounts.ToDictionary(account => account.Id, account => account.ProviderType))));

    /// <summary>Sums the running operations of each account's jobs, so every account shows its progress against its own limit.</summary>
    /// <param name="countsByJob">The operation counts per job and status, as the operation store reports them.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Every stored account, oldest first, with zero when none of its operations runs; a job whose account is gone counts for no account. Otherwise the first store failure.</returns>
    public Task<Result<IReadOnlyList<AccountRunningView>, StoreError>> RunningByAccountAsync(IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> countsByJob, CancellationToken cancellationToken)
        => jobs.ListAsync(cancellationToken)
            .BindAsync(jobList => accounts.ListAsync(cancellationToken)
                .MapAsync(allAccounts => (IReadOnlyList<AccountRunningView>)allAccounts.Select(account => new AccountRunningView(account.Id.Value, account.DisplayName, RunningOf(account, jobList, countsByJob), account.MaxConcurrentOperations)).ToList()));

    /// <summary>Reads the state of the items the given operations act on, and no other item of their jobs.</summary>
    /// <param name="operations">The operations whose items to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The item states by item id, or the first store failure.</returns>
    public async Task<Result<IReadOnlyDictionary<ItemId, CanonicalItemState>, StoreError>> ItemsAsync(IReadOnlyList<Operation> operations, CancellationToken cancellationToken)
    {
        Result<Dictionary<ItemId, CanonicalItemState>, StoreError> byItem = new Ok<Dictionary<ItemId, CanonicalItemState>>(new());
        foreach (var job in operations.GroupBy(operation => operation.SyncJobId))
            byItem = await byItem.BindAsync(found => states.ReadAsync(job.Key, job.Select(operation => operation.ItemId).ToHashSet(), cancellationToken).MapAsync(read => WithStates(found, read)));

        return byItem.Map(found => (IReadOnlyDictionary<ItemId, CanonicalItemState>)found);
    }

    /// <summary>The path of an item: remote, else local, else last known; empty when the daemon does not know the item.</summary>
    /// <param name="state">The item state, or <see langword="null"/> when unknown.</param>
    public static string PathOf(CanonicalItemState? state) => state?.Remote?.Path.Value ?? state?.Local?.Path.Value ?? state?.Known?.Path.Value ?? string.Empty;

    /// <summary>The size of an item: remote, else local, else last known; zero when the daemon does not know the item.</summary>
    /// <param name="state">The item state, or <see langword="null"/> when unknown.</param>
    public static long SizeOf(CanonicalItemState? state) => state?.Remote?.Size ?? state?.Local?.Size ?? state?.Known?.Size ?? 0;

    private static IReadOnlyDictionary<SyncJobId, string> ProvidersOf(IReadOnlyList<SyncJob> allJobs, Dictionary<AccountId, string> typeOf)
        => allJobs.Where(job => typeOf.ContainsKey(job.AccountId)).ToDictionary(job => job.Id, job => typeOf[job.AccountId]);

    private static Dictionary<ItemId, CanonicalItemState> WithStates(Dictionary<ItemId, CanonicalItemState> byItem, IReadOnlyList<CanonicalItemState> read)
    {
        foreach (var state in read)
            byItem[state.ItemId] = state;

        return byItem;
    }

    private static int RunningOf(Account account, IReadOnlyList<SyncJob> jobList, IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> countsByJob)
        => jobList.Where(job => job.AccountId == account.Id).Sum(job => countsByJob.TryGetValue(job.Id, out var counts) ? counts.GetValueOrDefault(OperationStatus.Running) : 0);
}
