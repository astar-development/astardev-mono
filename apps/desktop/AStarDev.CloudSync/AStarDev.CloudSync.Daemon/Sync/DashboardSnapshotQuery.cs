using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AStarDev.CloudSync.Daemon;

/// <summary>
/// Answers <see cref="GetDashboardSnapshot"/> from the <see cref="DashboardReader"/> and the <see cref="ActivityTracker"/>, and publishes <see cref="DashboardChanged"/> when the answer changes.
/// While a job is indexing, items done and total, throughput and time left are the <see cref="ActivityTracker"/>'s (<see cref="ActivityView.ItemsPerSecond"/>, <see cref="ActivityView.EtaSeconds"/>), the same the Activity screen shows.
/// Afterwards they describe transfers: operations completed out of all operations, the <see cref="TransferRate"/> and the time left at that rate.
/// </summary>
internal sealed class DashboardSnapshotQuery(DashboardReader reader, ActivityTracker tracker, TransferRate transferRate, IIpcServer server, IDatabaseWrites writes)
{
    private readonly StoreReadCache<DashboardReads> reads = new(writes);
    private readonly Lock gate = new();
    private Option<DashboardView> published = Option.None<DashboardView>();

    /// <summary>Reads the dashboard values now.</summary>
    /// <returns>The snapshot, or <see cref="HandlerFailed"/> carrying the first store failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<DashboardView, IpcError>> HandleAsync(GetDashboardSnapshot query, CancellationToken cancellationToken)
        => ViewOf(await reader.ReadAsync(await reader.CountAsync(cancellationToken), cancellationToken));

    /// <summary>Publishes <see cref="DashboardChanged"/> when the dashboard differs from the one published last. The first call always publishes. Skips the database reads while no write was committed since the last one; the <see cref="ActivityTracker"/> and the <see cref="TransferRate"/> are read
    /// every call, so progress, throughput and time left keep moving.</summary>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(CancellationToken cancellationToken)
        => await PublishIfChangedAsync(await reader.CountAsync(cancellationToken), cancellationToken);

    /// <summary>Like <see cref="PublishIfChangedAsync(CancellationToken)"/>, built from a count the caller already read.</summary>
    /// <param name="counts">The count of the queue to build from.</param>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(QueueCounts counts, CancellationToken cancellationToken)
        => ViewOf(await reads.ReadAsync(counts.Version, token => reader.ReadAsync(counts, token), cancellationToken)) switch
        {
            Ok<DashboardView, IpcError> dashboard => HasChanged(dashboard.Value) ? await server.PublishAsync(new DashboardChanged(dashboard.Value), cancellationToken) : new Ok<Unit, IpcError>(Unit.Instance),
            Fail<DashboardView, IpcError> fail => new Fail<Unit, IpcError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private Result<DashboardView, IpcError> ViewOf(Result<DashboardReads, IpcError> read)
        => read.Map(ok => ViewOf(ok));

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

    private DashboardView ViewOf(DashboardReads read)
    {
        var (providerHealth, counts, openConflicts, accountList, lastQueued, running, scopeUpdated, setup) = read;
        var activities = tracker.Current().Activities;
        var pending = counts.GetValueOrDefault(OperationStatus.Pending);
        var executing = counts.GetValueOrDefault(OperationStatus.Running);
        var completed = counts.GetValueOrDefault(OperationStatus.Completed);
        var providers = ProvidersOf(accountList);
        var reconciled = activities.Where(activity => activity.State == ActivityState.Healthy).Select(activity => (DateTimeOffset?)activity.UpdatedUtc).Max();
        var queued = lastQueued.ToNullable();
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
            EventsOf(reconciled, pending + executing == 0 && completed > 0 ? queued ?? DateTimeOffset.UnixEpoch : null, scopeUpdated.ToNullable()),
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
}
