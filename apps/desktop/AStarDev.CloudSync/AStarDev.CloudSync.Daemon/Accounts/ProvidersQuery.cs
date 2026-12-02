using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetProviders"/> from the registered <see cref="ICloudProvider"/> and the account, job, operation and provider state stores.</summary>
internal sealed class ProvidersQuery(ICloudProvider provider, IAccountStore accounts, ISyncJobStore jobs, IOperationStore operations, IProviderStateStore states, ILogger<ProvidersQuery> logger)
{
    /// <summary>
    /// Lists the registered provider and one set of figures per account. The provider holds one sign-in, so its quota is shown for every account that does not need to sign in again.
    /// </summary>
    /// <returns>The providers and the figures, or <see cref="HandlerFailed"/> carrying the first store failure worded for the user. A quota that cannot be read is logged and leaves the storage figures empty. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public Task<Result<ProvidersView, IpcError>> HandleAsync(GetProviders query, CancellationToken cancellationToken)
        => Read(accounts.ListAsync(cancellationToken), "accounts")
            .BindAsync(known => Read(jobs.ListAsync(cancellationToken), "sync jobs")
                .BindAsync(jobList => Read(operations.CountByJobAndStatusAsync(cancellationToken), "operation queue")
                    .BindAsync(async Task<Result<ProvidersView, IpcError>> (counts) => await (await Read(states.ListLastSyncAsync(cancellationToken), "last syncs"))
                        .MapAsync(lastSyncs => ViewAsync(known, jobList.ToLookup(job => job.AccountId), counts, lastSyncs, cancellationToken)))));

    private async Task<ProvidersView> ViewAsync(IReadOnlyList<Account> known, ILookup<AccountId, SyncJob> jobsByAccount, IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> counts, IReadOnlyDictionary<SyncJobId, DateTimeOffset> lastSyncs, CancellationToken cancellationToken)
    {
        var drives = await Task.WhenAll(known.Select(account => DriveAsync(account, cancellationToken)));
        var insights = known.Zip(drives, (account, drive) => InsightsOf(account, [.. jobsByAccount[account.Id].Select(job => job.Id)], counts, lastSyncs, drive)).ToList();

        return new ProvidersView([new ProviderView(ApplicationConstants.OneDriveProviderType, [.. provider.Features.SelectMany(CapabilitiesOf)])], insights);
    }

    private async Task<Option<ProviderDriveInfo>> DriveAsync(Account account, CancellationToken cancellationToken)
    {
        if (account.Status == AccountStatus.ReauthenticationRequired) return Option.None<ProviderDriveInfo>();

        var info = await provider.GetDriveInfoAsync(account.AccountIdentifier, cancellationToken);
        if (info is Fail<ProviderDriveInfo, ProviderError> failure) DaemonLog.DriveInfoUnavailable(logger, ProviderErrorMessages.Describe(failure.Error), ErrorInfo.CodeOf(failure.Error.Value));

        return info.Match(Option.Some, _ => Option.None<ProviderDriveInfo>());
    }

    private static ProviderInsightsView InsightsOf(Account account, HashSet<SyncJobId> accountJobs, IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> counts, IReadOnlyDictionary<SyncJobId, DateTimeOffset> lastSyncs, Option<ProviderDriveInfo> drive)
    {
        var own = accountJobs.Where(counts.ContainsKey).Select(job => counts[job]).ToList();
        var synced = accountJobs.Where(lastSyncs.ContainsKey).Select(job => (DateTimeOffset?)lastSyncs[job]).Max();
        return new ProviderInsightsView(
            account.Id.Value,
            synced,
            drive is Option<ProviderDriveInfo>.Some used ? used.Value.UsedBytes : null,
            drive is Option<ProviderDriveInfo>.Some total ? total.Value.TotalBytes : null,
            Count(own, OperationStatus.Pending),
            Count(own, OperationStatus.Running),
            Count(own, OperationStatus.Failed) + Count(own, OperationStatus.DeadLetter),
            Count(own, OperationStatus.Completed));
    }

    private static int Count(IReadOnlyList<IReadOnlyDictionary<OperationStatus, int>> perJob, OperationStatus status) => perJob.Sum(counts => counts.GetValueOrDefault(status));

    private static IEnumerable<ProviderCapability> CapabilitiesOf(ProviderFeature feature) => Enum.TryParse<ProviderCapability>(feature.ToString(), out var capability) ? [capability] : [];

    private static Task<Result<T, IpcError>> Read<T>(Task<Result<T, StoreError>> read, string subject)
        => read.MapErrorAsync(error => Failure(error, subject));

    private static IpcError Failure(StoreError error, string subject) => new HandlerFailed(StoreErrorMessages.Describe(error, "read", subject));
}
