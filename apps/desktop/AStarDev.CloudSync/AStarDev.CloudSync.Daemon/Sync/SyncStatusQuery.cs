using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetSyncStatus"/> from the operation store, the provider health check and the <see cref="ActivityTracker"/>, and publishes <see cref="SyncStatusChanged"/> when the answer changes.</summary>
internal sealed class SyncStatusQuery(IOperationStore operations, HealthCheckService health, ActivityTracker tracker, IIpcServer server, IDatabaseWrites writes, OperationScheduler scheduler)
{
    private readonly StoreReadCache<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts)> reads = new(writes);
    private readonly Lock gate = new();
    private Option<SyncStatusView> published = Option.None<SyncStatusView>();

    /// <summary>Reads the status bar values now.</summary>
    /// <returns>The status, or <see cref="HandlerFailed"/> carrying the queue failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<SyncStatusView, IpcError>> HandleAsync(GetSyncStatus query, CancellationToken cancellationToken)
        => ViewOf(await ReadAsync(await QueueCounts.ReadAsync(operations, writes, cancellationToken), cancellationToken));

    /// <summary>Publishes <see cref="SyncStatusChanged"/> when the status differs from the one published last. The first call always publishes. Skips the database reads while no write was committed since the last one; the <see cref="ActivityTracker"/> is read every call.</summary>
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
            Ok<SyncStatusView, IpcError> status => HasChanged(status.Value) ? await server.PublishAsync(new SyncStatusChanged(status.Value), cancellationToken) : new Ok<Unit, IpcError>(Unit.Instance),
            Fail<SyncStatusView, IpcError> fail => new Fail<Unit, IpcError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private async Task<Result<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts), IpcError>> ReadAsync(QueueCounts queued, CancellationToken cancellationToken)
    {
        var report = await health.CheckHealthAsync(registration => registration.Name == ApplicationConstants.ProviderHealthCheckName, cancellationToken);

        return queued.ByStatus switch
        {
            Ok<IReadOnlyDictionary<OperationStatus, int>, StoreError> counts => new Ok<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts), IpcError>((report.Status, counts.Value)),
            Fail<IReadOnlyDictionary<OperationStatus, int>, StoreError> fail => new Fail<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts), IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", "operation queue"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private Result<SyncStatusView, IpcError> ViewOf(Result<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts), IpcError> read) => read switch
    {
        Ok<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts), IpcError> ok => new Ok<SyncStatusView, IpcError>(ViewOf(ok.Value.Health, ok.Value.Counts)),
        Fail<(HealthStatus Health, IReadOnlyDictionary<OperationStatus, int> Counts), IpcError> fail => new Fail<SyncStatusView, IpcError>(fail.Error),
        _ => throw new InvalidOperationException("Unexpected result type.")
    };

    private bool HasChanged(SyncStatusView status)
    {
        lock (gate)
        {
            if (published is Option<SyncStatusView>.Some last && last.Value == status) return false;

            published = Option.Some(status);

            return true;
        }
    }

    private SyncStatusView ViewOf(HealthStatus health, IReadOnlyDictionary<OperationStatus, int> counts)
        => new(
            ProviderHealthOf(health),
            counts.GetValueOrDefault(OperationStatus.Pending) + counts.GetValueOrDefault(OperationStatus.Running) + counts.GetValueOrDefault(OperationStatus.Failed),
            counts.GetValueOrDefault(OperationStatus.DeadLetter) + tracker.StoppedJobs(),
            tracker.Current().Activities.Select(activity => (DateTimeOffset?)activity.UpdatedUtc).Max(),
            scheduler.IsPaused);

    private static ProviderHealthState ProviderHealthOf(HealthStatus health) => health switch
    {
        HealthStatus.Healthy => ProviderHealthState.Healthy,
        HealthStatus.Degraded => ProviderHealthState.Degraded,
        _ => ProviderHealthState.Unhealthy
    };
}
