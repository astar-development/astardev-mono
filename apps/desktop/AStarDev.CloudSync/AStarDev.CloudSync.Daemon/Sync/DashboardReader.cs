using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Reads everything the dashboard takes from the state database: the provider health check, the open conflicts, the accounts and their folder selection, and the operation queue through the <see cref="DashboardQueueReader"/>.</summary>
internal sealed class DashboardReader(HealthCheckService health, IConflictStore conflicts, IAccountStore accounts, ISyncScopeStore scopes, DashboardQueueReader queue)
{
    /// <summary>Counts the queue.</summary>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The count, which carries its own store failure.</returns>
    public Task<QueueCounts> CountAsync(CancellationToken cancellationToken)
        => queue.CountAsync(cancellationToken);

    /// <summary>Reads the dashboard values now.</summary>
    /// <param name="queued">The count of the queue to build from.</param>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The values, or <see cref="HandlerFailed"/> carrying the first store failure worded for the user.</returns>
    public async Task<Result<DashboardReads, IpcError>> ReadAsync(QueueCounts queued, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(registration => registration.Name == ApplicationConstants.ProviderHealthCheckName, cancellationToken);

        return await Read(Task.FromResult(queued.ByStatus), "operation queue")
            .BindAsync(counts => Read(conflicts.CountOpenAsync(cancellationToken), "conflicts")
                .BindAsync(open => AccountsAsync(cancellationToken)
                    .BindAsync(async Task<Result<DashboardReads, IpcError>> (found) => (await queue.ReadAsync(cancellationToken))
                        .Map(read => new DashboardReads(report.Status, counts, open, found.Accounts, read.LastQueued, read.Running, read.ScopeUpdated, found.Setup)))));
    }

    /// <summary>Words a store failure of a dashboard read for the user.</summary>
    /// <param name="read">The read.</param>
    /// <param name="subject">What was being read, as the message names it.</param>
    /// <returns>The read, with a failure turned into <see cref="HandlerFailed"/>.</returns>
    public static Task<Result<T, IpcError>> Read<T>(Task<Result<T, StoreError>> read, string subject)
        => read.MapErrorAsync(error => Failure(error, subject));

    private Task<Result<(IReadOnlyList<Account> Accounts, DashboardSetup Setup), IpcError>> AccountsAsync(CancellationToken cancellationToken)
        => Read(accounts.ListAsync(cancellationToken), "accounts")
            .BindAsync(async Task<Result<(IReadOnlyList<Account> Accounts, DashboardSetup Setup), IpcError>> (accountList) => (await Read(SetupAsync(accountList, cancellationToken), "folder selection"))
                .Map(setup => (accountList, setup)));

    private async Task<Result<DashboardSetup, StoreError>> SetupAsync(IReadOnlyList<Account> accountList, CancellationToken cancellationToken)
        => accountList.Count == 0 ? new Ok<DashboardSetup, StoreError>(DashboardSetup.NoAccount) : (await scopes.HasAnyIncludedAsync(cancellationToken)).Map(included => included ? DashboardSetup.Ready : DashboardSetup.NoFolders);

    private static IpcError Failure(StoreError error, string subject) => new HandlerFailed(StoreErrorMessages.Describe(error, "read", subject));
}
