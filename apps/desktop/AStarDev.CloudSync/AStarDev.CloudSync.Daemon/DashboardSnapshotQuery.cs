using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Answers <see cref="GetDashboardSnapshot"/> from the operation, conflict, account and journal stores, the provider health check and the <see cref="ActivityTracker"/>, and publishes <see cref="DashboardChanged"/> when the answer changes.
/// While a job is indexing, items done and total, throughput and time left are the <see cref="ActivityTracker"/>'s (<see cref="ActivityView.ItemsPerSecond"/>, <see cref="ActivityView.EtaSeconds"/>), the same the Activity screen shows.
/// Afterwards they describe transfers: operations completed out of all operations, the <see cref="TransferRate"/> and the time left at that rate.
/// </summary>
internal sealed class DashboardSnapshotQuery(IOperationStore operations, IConflictStore conflicts, IAccountStore accounts, ISyncJobStore jobs, ISyncScopeStore scopes, IEventJournal journal, CanonicalStateReader states, HealthCheckService health, ActivityTracker tracker, TransferRate transferRate, IIpcServer server, TimeProvider timeProvider, IDatabaseWrites writes)
{
    private static readonly string[] ScopeEvents = ["SyncScopeAdded", "SyncScopeRemoved"];

    private readonly StoreReadCache<DashboardReads> reads = new(writes);
    private readonly object gate = new();
    private Option<DashboardView> published = Option.None<DashboardView>();

    /// <summary>Reads the dashboard values now.</summary>
    /// <returns>The snapshot, or <see cref="HandlerFailed"/> carrying the first store failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DashboardView, IpcError>> HandleAsync(GetDashboardSnapshot query, CancellationToken cancellationToken)
        => ViewOf(await ReadAsync(cancellationToken));

    /// <summary>Publishes <see cref="DashboardChanged"/> when the dashboard differs from the one published last. The first call always publishes. Skips the database reads while no write was committed since the last one; the <see cref="ActivityTracker"/> and the <see cref="TransferRate"/> are read every call, so progress, throughput and time left keep moving.</summary>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(CancellationToken cancellationToken)
        => ViewOf(await reads.ReadAsync(ReadAsync, cancellationToken)) switch
        {
            Ok<DashboardView> dashboard => HasChanged(dashboard.Value) ? await server.PublishAsync(new DashboardChanged(dashboard.Value), cancellationToken) : new Ok<Unit>(default),
            Fail<IpcError> fail => fail
        };

    private async Task<Result<DashboardReads, IpcError>> ReadAsync(CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(registration => registration.Name == ApplicationConstants.ProviderHealthCheckName, cancellationToken);

        return await Read(operations.CountByStatusAsync(cancellationToken), "operation queue")
            .BindAsync(counts => Read(conflicts.CountOpenAsync(cancellationToken), "conflicts")
                .BindAsync(open => AccountsAsync(cancellationToken)
                    .BindAsync(found => QueueAsync(cancellationToken)
                        .MapAsync(queue => new DashboardReads(report.Status, counts, open, found.Accounts, queue.Newest, queue.Running, queue.ScopeEntries, found.Setup)))));
    }

    private Task<Result<(IReadOnlyList<Account> Accounts, DashboardSetup Setup), IpcError>> AccountsAsync(CancellationToken cancellationToken)
        => Read(accounts.ListAsync(cancellationToken), "accounts")
            .BindAsync(accountList => Read(SetupAsync(accountList, cancellationToken), "folder selection")
                .MapAsync(setup => (accountList, setup)));

    private Task<Result<(IReadOnlyList<Operation> Newest, IReadOnlyList<DashboardOperationView> Running, IReadOnlyList<JournalEntry> ScopeEntries), IpcError>> QueueAsync(CancellationToken cancellationToken)
        => Read(operations.ListNewestAsync(Enum.GetValues<OperationStatus>(), 1, cancellationToken), "operation queue")
            .BindAsync(newest => Read(operations.ListNewestAsync([OperationStatus.Running], int.MaxValue, cancellationToken), "operation queue")
                .BindAsync(runningOperations => Read(journal.ListAsync(DateTimeOffset.UnixEpoch, timeProvider.GetUtcNow().AddDays(1), ScopeEvents, cancellationToken), "recent events")
                    .BindAsync(scopeEntries => Read(RunningAsync(runningOperations, cancellationToken), "running operations")
                        .MapAsync(running => (newest, running, scopeEntries)))));

    private Result<DashboardView, IpcError> ViewOf(Result<DashboardReads, IpcError> read)
        => read.Map(ok => ViewOf(ok.ProviderHealth, ok.Counts, ok.OpenConflicts, ok.Accounts, ok.Newest, ok.Running, ok.ScopeEntries, ok.Setup));

    private async Task<Result<IReadOnlyList<DashboardOperationView>, StoreError>> RunningAsync(IReadOnlyList<Operation> running, CancellationToken cancellationToken)
    {
        Result<Dictionary<ItemId, string>, StoreError> paths = new Ok<Dictionary<ItemId, string>>(new());
        foreach (var job in running.GroupBy(operation => operation.SyncJobId))
            paths = await paths.BindAsync(found => states.ReadAsync(job.Key, job.Select(operation => operation.ItemId).ToHashSet(), cancellationToken).MapAsync(read => WithPaths(found, read)));

        return paths.Map(found => (IReadOnlyList<DashboardOperationView>)running.Select(operation => new DashboardOperationView(operation.Type.ToString(), found.GetValueOrDefault(operation.ItemId, string.Empty))).ToList());
    }

    private static Dictionary<ItemId, string> WithPaths(Dictionary<ItemId, string> paths, IReadOnlyList<CanonicalItemState> read)
    {
        foreach (var state in read)
            paths[state.ItemId] = state.Remote?.Path.Value ?? state.Local?.Path.Value ?? state.Known?.Path.Value ?? string.Empty;

        return paths;
    }

    private bool HasChanged(DashboardView dashboard)
    {
        lock (gate)
        {
            if (published.Value is Some<DashboardView> last && Same(last.Value, dashboard)) return false;

            published = Option.Some(dashboard);

            return true;
        }
    }

    private static bool Same(DashboardView left, DashboardView right)
        => left with { Providers = [], Activities = [], Events = [] } == right with { Providers = [], Activities = [], Events = [] }
            && left.Providers.SequenceEqual(right.Providers)
            && left.Activities.SequenceEqual(right.Activities)
            && left.Events.SequenceEqual(right.Events);

    private DashboardView ViewOf(HealthStatus providerHealth, IReadOnlyDictionary<OperationStatus, int> counts, int openConflicts, IReadOnlyList<Account> accountList, IReadOnlyList<Operation> queue, IReadOnlyList<DashboardOperationView> running, IReadOnlyList<JournalEntry> scopeEntries, DashboardSetup setup)
    {
        var activities = tracker.Current().Activities;
        var pending = counts.GetValueOrDefault(OperationStatus.Pending);
        var executing = counts.GetValueOrDefault(OperationStatus.Running);
        var completed = counts.GetValueOrDefault(OperationStatus.Completed);
        var providers = ProvidersOf(accountList);
        var reconciled = activities.Where(activity => activity.State == ActivityState.Healthy).Select(activity => (DateTimeOffset?)activity.UpdatedUtc).Max();
        var queued = queue.Select(operation => (DateTimeOffset?)operation.CreatedUtc).Max();
        var (done, total, rate, remaining) = ProgressOf(activities, counts);

        return new DashboardView(
            ProviderHealthOf(providerHealth),
            StageOf(activities, pending + executing, completed),
            reconciled,
            activities.Select(activity => (DateTimeOffset?)activity.UpdatedUtc).Max(),
            LastCompleted(),
            done,
            total,
            rate,
            remaining,
            providers,
            pending,
            executing,
            completed,
            counts.GetValueOrDefault(OperationStatus.Failed),
            openConflicts,
            counts.GetValueOrDefault(OperationStatus.DeadLetter) + tracker.StoppedJobs(),
            providers.Count(provider => provider.Health != ProviderHealthState.Healthy),
            running,
            EventsOf(reconciled, pending + executing == 0 && completed > 0 ? queued ?? DateTimeOffset.UnixEpoch : null, scopeEntries.Select(entry => (DateTimeOffset?)entry.OccurredUtc).Max()),
            setup);
    }

    private (long Done, long? Total, double? Rate, TimeSpan? Remaining) ProgressOf(IReadOnlyList<ActivityView> activities, IReadOnlyDictionary<OperationStatus, int> counts)
    {
        var completed = counts.GetValueOrDefault(OperationStatus.Completed);
        var all = completed + counts.GetValueOrDefault(OperationStatus.Pending) + counts.GetValueOrDefault(OperationStatus.Running) + counts.GetValueOrDefault(OperationStatus.Failed) + counts.GetValueOrDefault(OperationStatus.DeadLetter);
        var perSecond = transferRate.Record(completed);
        if (!activities.Any(activity => activity.State == ActivityState.InitialIndexing)) return (completed, all, perSecond, perSecond is { } speed && all > completed ? TimeSpan.FromSeconds((all - completed) / speed) : null);

        var (rate, remaining) = CrawlEstimate(activities);

        return (activities.Sum(activity => activity.ItemsDone), activities.All(activity => activity.ItemsTotal is not null) ? activities.Sum(activity => activity.ItemsTotal!.Value) : null, rate, remaining);
    }

    private DateTimeOffset? LastCompleted() => transferRate.LastCompletedUtc.Value is Some<DateTimeOffset> at ? at.Value : null;

    private static (double? Rate, TimeSpan? Remaining) CrawlEstimate(IReadOnlyList<ActivityView> activities)
    {
        var rates = activities.Where(activity => activity.ItemsPerSecond is not null).Select(activity => activity.ItemsPerSecond!.Value).ToList();
        var remaining = activities.Where(activity => activity.EtaSeconds is not null).Select(activity => (int?)activity.EtaSeconds!.Value).Max();

        return (rates.Count == 0 ? null : rates.Sum(), remaining is { } seconds ? TimeSpan.FromSeconds(seconds) : null);
    }

    private static IReadOnlyList<string> EventsOf(DateTimeOffset? reconciled, DateTimeOffset? drained, DateTimeOffset? scopeUpdated)
        => new[] { ("ReconciliationCompleted", reconciled), ("QueueDrained", drained), ("SyncScopeUpdated", scopeUpdated) }
            .Where(item => item.Item2 is not null)
            .OrderByDescending(item => item.Item2)
            .Select(item => item.Item1)
            .ToList();

    private static IReadOnlyList<DashboardProviderView> ProvidersOf(IReadOnlyList<Account> accountList)
        => accountList.Select(account => new DashboardProviderView(account.DisplayName, account.Status == AccountStatus.ReauthenticationRequired ? ProviderHealthState.Degraded : ProviderHealthState.Healthy)).ToList();

    private async Task<Result<DashboardSetup, StoreError>> SetupAsync(IReadOnlyList<Account> accountList, CancellationToken cancellationToken)
        => accountList.Count == 0 ? new Ok<DashboardSetup>(DashboardSetup.NoAccount) : await jobs.ListAsync(cancellationToken).BindAsync(jobList => SetupOfAsync(jobList, cancellationToken));

    private async Task<Result<DashboardSetup, StoreError>> SetupOfAsync(IReadOnlyList<SyncJob> jobList, CancellationToken cancellationToken)
    {
        foreach (var job in jobList)
        {
            var selected = await scopes.ListAsync(job.Id, cancellationToken).MapAsync(found => found.Count > 0);
            if (selected.Value is not Ok<bool> { Value: false }) return selected.Map(_ => DashboardSetup.Ready);
        }

        return new Ok<DashboardSetup>(DashboardSetup.NoFolders);
    }

    private static DashboardStage? StageOf(IReadOnlyList<ActivityView> activities, int queued, int completed)
    {
        if (activities.Any(activity => activity.State == ActivityState.InitialIndexing)) return DashboardStage.EnumerateRemoteState;
        if (queued > 0) return DashboardStage.ExecuteQueue;
        if (activities.Any(activity => activity.State == ActivityState.Working)) return DashboardStage.AnalyseChanges;

        return completed > 0 || activities.Any(activity => activity.State == ActivityState.Healthy) ? DashboardStage.ExecuteQueue : null;
    }

    private static ProviderHealthState ProviderHealthOf(HealthStatus health) => health switch
    {
        HealthStatus.Healthy => ProviderHealthState.Healthy,
        HealthStatus.Degraded => ProviderHealthState.Degraded,
        _ => ProviderHealthState.Unhealthy
    };

    private static Task<Result<T, IpcError>> Read<T>(Task<Result<T, StoreError>> read, string subject)
        => read.MapErrorAsync(error => Failure(error, subject));

    private static IpcError Failure(StoreError error, string subject) => new HandlerFailed(StoreErrorMessages.Describe(error, "read", subject));
}
