using System.Collections.Immutable;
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
    private static readonly string[] scopeEvents = ["SyncScopeAdded", "SyncScopeExcluded", "SyncScopeRemoved"];

    private readonly StoreReadCache<DashboardReads> reads = new(writes);
    private readonly Lock gate = new();
    private Option<DashboardView> published = Option.None<DashboardView>();

    /// <summary>Reads the dashboard values now.</summary>
    /// <returns>The snapshot, or <see cref="HandlerFailed"/> carrying the first store failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DashboardView, IpcError>> HandleAsync(GetDashboardSnapshot query, CancellationToken cancellationToken)
        => ViewOf(await ReadAsync(await QueueCounts.ReadAsync(operations, writes, cancellationToken), cancellationToken));

    /// <summary>Publishes <see cref="DashboardChanged"/> when the dashboard differs from the one published last. The first call always publishes. Skips the database reads while no write was committed since the last one; the <see cref="ActivityTracker"/> and the <see cref="TransferRate"/> are read every call, so progress, throughput and time left keep moving.</summary>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(CancellationToken cancellationToken)
        => await PublishIfChangedAsync(await QueueCounts.ReadAsync(operations, writes, cancellationToken), cancellationToken);

    /// <summary>Like <see cref="PublishIfChangedAsync(CancellationToken)"/>, built from a count the caller already read.</summary>
    /// <param name="counts">The count of the queue to build from.</param>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(QueueCounts counts, CancellationToken cancellationToken)
        => ViewOf(await reads.ReadAsync(counts.Version, token => ReadAsync(counts, token), cancellationToken)) switch
        {
            Ok<DashboardView, IpcError> dashboard => HasChanged(dashboard.Value) ? await server.PublishAsync(new DashboardChanged(dashboard.Value), cancellationToken) : new Ok<Unit, IpcError>(Unit.Instance),
            Fail<DashboardView, IpcError> fail => new Fail<Unit, IpcError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<DashboardReads, IpcError>> ReadAsync(QueueCounts queued, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(registration => registration.Name == ApplicationConstants.ProviderHealthCheckName, cancellationToken);

        return await Read(Task.FromResult(queued.ByStatus), "operation queue")
            .BindAsync(counts => Read(conflicts.CountOpenAsync(cancellationToken), "conflicts")
                .BindAsync(open => AccountsAsync(cancellationToken)
                    .BindAsync(async Task<Result<DashboardReads, IpcError>> (found) => (await QueueAsync(cancellationToken))
                        .Map(queue => new DashboardReads(report.Status, counts, open, found.Accounts, queue.Newest, queue.Running, queue.ScopeEntries, found.Setup)))));
    }

    private Task<Result<(IReadOnlyList<Account> Accounts, DashboardSetup Setup), IpcError>> AccountsAsync(CancellationToken cancellationToken)
        => Read(accounts.ListAsync(cancellationToken), "accounts")
            .BindAsync(async Task<Result<(IReadOnlyList<Account> Accounts, DashboardSetup Setup), IpcError>> (accountList) => (await Read(SetupAsync(accountList, cancellationToken), "folder selection"))
                .Map(setup => (accountList, setup)));

    private Task<Result<(IReadOnlyList<Operation> Newest, IReadOnlyList<DashboardOperationView> Running, IReadOnlyList<JournalEntry> ScopeEntries), IpcError>> QueueAsync(CancellationToken cancellationToken)
        => Read(operations.ListNewestAsync(Enum.GetValues<OperationStatus>(), 1, cancellationToken), "operation queue")
            .BindAsync(newest => Read(operations.ListNewestAsync([OperationStatus.Running], int.MaxValue, cancellationToken), "operation queue")
                .BindAsync(runningOperations => Read(journal.ListAsync(DateTimeOffset.UnixEpoch, timeProvider.GetUtcNow().AddDays(1), scopeEvents, cancellationToken), "recent events")
                    .BindAsync(async Task<Result<(IReadOnlyList<Operation> Newest, IReadOnlyList<DashboardOperationView> Running, IReadOnlyList<JournalEntry> ScopeEntries), IpcError>> (scopeEntries) => (await Read(RunningAsync(runningOperations, cancellationToken), "running operations"))
                        .Map(running => (newest, running, scopeEntries)))));

    private Result<DashboardView, IpcError> ViewOf(Result<DashboardReads, IpcError> read)
        => read.Map(ok => ViewOf(ok.ProviderHealth, ok.Counts, ok.OpenConflicts, ok.Accounts, ok.Newest, ok.Running, ok.ScopeEntries, ok.Setup));

    private Task<Result<IReadOnlyList<DashboardOperationView>, StoreError>> RunningAsync(IReadOnlyList<Operation> running, CancellationToken cancellationToken)
        => running.GroupBy(operation => operation.SyncJobId)
            .FoldAsync(ImmutableDictionary<ItemId, string>.Empty, async (found, job) => (await states.ReadAsync(job.Key, job.Select(operation => operation.ItemId).ToHashSet(), cancellationToken)).Map(read => found.SetItems(read.Select(state => KeyValuePair.Create(state.ItemId, state.PathOrEmpty)))))
            .BindAsync(found => Task.FromResult(Result.Success<IReadOnlyList<DashboardOperationView>, StoreError>([.. running.Select(operation => new DashboardOperationView(operation.Type.ToString(), found.GetValueOrDefault(operation.ItemId, string.Empty)))])));



    private bool HasChanged(DashboardView dashboard)
    {
        lock (gate)
        {
            if (published is Option<DashboardView>.Some last && Same(last.Value, dashboard)) return false;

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
            StageOf(activities, pending + executing, completed).ToNullable(),
            reconciled,
            activities.Select(activity => (DateTimeOffset?)activity.UpdatedUtc).Max(),
            transferRate.LastCompletedUtc.ToNullable(),
            done,
            total.ToNullable(),
            rate.ToNullable(),
            remaining.ToNullable(),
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

    private (long Done, Option<long> Total, Option<double> Rate, Option<TimeSpan> Remaining) ProgressOf(IReadOnlyList<ActivityView> activities, IReadOnlyDictionary<OperationStatus, int> counts)
    {
        var completed = counts.GetValueOrDefault(OperationStatus.Completed);
        long all = completed + counts.GetValueOrDefault(OperationStatus.Pending) + counts.GetValueOrDefault(OperationStatus.Running) + counts.GetValueOrDefault(OperationStatus.Failed) + counts.GetValueOrDefault(OperationStatus.DeadLetter);
        var perSecond = transferRate.Record(completed);
        if (!activities.Any(activity => activity.State == ActivityState.InitialIndexing)) return (completed, Option.Some(all), perSecond, perSecond.Bind(speed => all > completed ? Option.Some(TimeSpan.FromSeconds((all - completed) / speed)) : Option.None<TimeSpan>()));

        var (rate, remaining) = CrawlEstimate(activities);

        return (activities.Sum(activity => activity.ItemsDone), TotalOf(activities), rate, remaining);
    }

    private static Option<long> TotalOf(IReadOnlyList<ActivityView> activities)
        => activities.All(activity => activity.ItemsTotal is not null) ? Option.Some(activities.Sum(activity => activity.ItemsTotal.GetValueOrDefault())) : Option.None<long>();

    private static (Option<double> Rate, Option<TimeSpan> Remaining) CrawlEstimate(IReadOnlyList<ActivityView> activities)
    {
        var rates = activities.Select(activity => activity.ItemsPerSecond).OfType<double>().ToList();
        var remaining = activities.Select(activity => activity.EtaSeconds).OfType<int>().ToList();

        return (rates.Count == 0 ? Option.None<double>() : Option.Some(rates.Sum()), remaining.Count == 0 ? Option.None<TimeSpan>() : Option.Some(TimeSpan.FromSeconds(remaining.Max())));
    }

    private static IReadOnlyList<string> EventsOf(DateTimeOffset? reconciled, DateTimeOffset? drained, DateTimeOffset? scopeUpdated)
        => [.. new[] { ("ReconciliationCompleted", reconciled), ("QueueDrained", drained), ("SyncScopeUpdated", scopeUpdated) }
            .Where(item => item.Item2 is not null)
            .OrderByDescending(item => item.Item2)
            .Select(item => item.Item1)];

    private static IReadOnlyList<DashboardProviderView> ProvidersOf(IReadOnlyList<Account> accountList)
        => [.. accountList.Select(account => new DashboardProviderView(account.DisplayName, account.Status == AccountStatus.ReauthenticationRequired ? ProviderHealthState.Degraded : ProviderHealthState.Healthy))];

    private async Task<Result<DashboardSetup, StoreError>> SetupAsync(IReadOnlyList<Account> accountList, CancellationToken cancellationToken)
        => accountList.Count == 0 ? new Ok<DashboardSetup, StoreError>(DashboardSetup.NoAccount) : await jobs.ListAsync(cancellationToken).BindAsync(jobList => SetupOfAsync(jobList, cancellationToken));

    private async Task<Result<DashboardSetup, StoreError>> SetupOfAsync(IReadOnlyList<SyncJob> jobList, CancellationToken cancellationToken)
    {
        foreach (var job in jobList)
        {
            var selected = (await scopes.ListAsync(job.Id, cancellationToken)).Map(found => found.Any(scope => !scope.IsExcluded));
            if (selected is not Ok<bool, StoreError> { Value: false }) return selected.Map(_ => DashboardSetup.Ready);
        }

        return new Ok<DashboardSetup, StoreError>(DashboardSetup.NoFolders);
    }

    private static Option<DashboardStage> StageOf(IReadOnlyList<ActivityView> activities, int queued, int completed)
    {
        if (activities.Any(activity => activity.State == ActivityState.InitialIndexing)) return Option.Some(DashboardStage.EnumerateRemoteState);
        if (queued > 0) return Option.Some(DashboardStage.ExecuteQueue);
        if (activities.Any(activity => activity.State == ActivityState.Working)) return Option.Some(DashboardStage.AnalyseChanges);

        return completed > 0 || activities.Any(activity => activity.State == ActivityState.Healthy) ? Option.Some(DashboardStage.ExecuteQueue) : Option.None<DashboardStage>();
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
