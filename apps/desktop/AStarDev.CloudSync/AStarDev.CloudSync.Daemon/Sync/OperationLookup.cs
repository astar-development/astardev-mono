using System.Collections.Immutable;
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
        => ByJobAsync(account => account.ProviderType, cancellationToken);

    /// <summary>Maps each job to the display name of its account. A job whose account is gone is left out.</summary>
    /// <returns>The account name of every known job, or the first store failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<IReadOnlyDictionary<SyncJobId, string>, StoreError>> AccountNamesAsync(CancellationToken cancellationToken)
        => ByJobAsync(account => account.DisplayName, cancellationToken);

    /// <summary>Sums the running operations of each account's jobs, so every account shows its progress against its own limit.</summary>
    /// <param name="countsByJob">The operation counts per job and status, as the operation store reports them.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Every stored account, oldest first, with zero when none of its operations runs; a job whose account is gone counts for no account. Otherwise the first store failure.</returns>
    public Task<Result<IReadOnlyList<AccountRunningView>, StoreError>> RunningByAccountAsync(IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> countsByJob, CancellationToken cancellationToken)
        => jobs.ListAsync(cancellationToken)
            .BindAsync(async Task<Result<IReadOnlyList<AccountRunningView>, StoreError>> (jobList) => (await accounts.ListAsync(cancellationToken))
                .Map(allAccounts => (IReadOnlyList<AccountRunningView>)[.. allAccounts.Select(account => new AccountRunningView(account.Id.Value, account.DisplayName, RunningOf(account, jobList, countsByJob), account.MaxConcurrentOperations))]));

    /// <summary>Reads the state of the items the given operations act on, and no other item of their jobs.</summary>
    /// <param name="operations">The operations whose items to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read and surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The item states by item id, or the first store failure.</returns>
    public Task<Result<IReadOnlyDictionary<ItemId, CanonicalItemState>, StoreError>> ItemsAsync(IReadOnlyList<Operation> operations, CancellationToken cancellationToken)
        => operations.GroupBy(operation => operation.SyncJobId)
            .FoldAsync(ImmutableDictionary<ItemId, CanonicalItemState>.Empty, async (found, job) => (await states.ReadAsync(job.Key, job.Select(operation => operation.ItemId).ToHashSet(), cancellationToken)).Map(read => found.SetItems(read.Select(state => KeyValuePair.Create(state.ItemId, state)))))
            .BindAsync(found => Task.FromResult(Result.Success<IReadOnlyDictionary<ItemId, CanonicalItemState>, StoreError>(found)));

    /// <summary>The path of an item: remote, else local, else last known; empty when the daemon does not know the item.</summary>
    /// <param name="state">The item state, or <see langword="null"/> when unknown.</param>
    public static string PathOf(CanonicalItemState? state) => state?.Remote?.Path.Value ?? state?.Local?.Path.Value ?? state?.Known?.Path.Value ?? string.Empty;

    /// <summary>The size of an item: remote, else local, else last known; zero when the daemon does not know the item.</summary>
    /// <param name="state">The item state, or <see langword="null"/> when unknown.</param>
    public static long SizeOf(CanonicalItemState? state) => state?.Remote?.Size ?? state?.Local?.Size ?? state?.Known?.Size ?? 0;

    private Task<Result<IReadOnlyDictionary<SyncJobId, string>, StoreError>> ByJobAsync(Func<Account, string> valueOf, CancellationToken cancellationToken)
        => jobs.ListAsync(cancellationToken)
            .BindAsync(async Task<Result<IReadOnlyDictionary<SyncJobId, string>, StoreError>> (allJobs) => (await accounts.ListAsync(cancellationToken))
                .Map(allAccounts => PerJob(allJobs, allAccounts.ToDictionary(account => account.Id, valueOf))));

    private static IReadOnlyDictionary<SyncJobId, string> PerJob(IReadOnlyList<SyncJob> allJobs, Dictionary<AccountId, string> ofAccount)
        => allJobs.Where(job => ofAccount.ContainsKey(job.AccountId)).ToDictionary(job => job.Id, job => ofAccount[job.AccountId]);

    private static int RunningOf(Account account, IReadOnlyList<SyncJob> jobList, IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> countsByJob)
        => jobList.Where(job => job.AccountId == account.Id).Sum(job => countsByJob.TryGetValue(job.Id, out var counts) ? counts.GetValueOrDefault(OperationStatus.Running) : 0);
}
