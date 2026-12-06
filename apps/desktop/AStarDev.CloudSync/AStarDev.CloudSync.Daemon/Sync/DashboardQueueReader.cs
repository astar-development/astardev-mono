using System.Collections.Immutable;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Reads what the dashboard takes from the operation queue and what moves with it: the counts, the newest and the running operations, and when a folder selection last changed.</summary>
internal sealed class DashboardQueueReader(IOperationStore operations, IEventJournal journal, CanonicalStateReader states, TimeProvider timeProvider, IDatabaseWrites writes)
{
    private static readonly string[] scopeEvents = ["SyncScopeAdded", "SyncScopeExcluded", "SyncScopeRemoved"];

    /// <summary>Counts the queue.</summary>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The count, which carries its own store failure.</returns>
    public Task<QueueCounts> CountAsync(CancellationToken cancellationToken)
        => QueueCounts.ReadAsync(operations, writes, cancellationToken);

    /// <summary>Reads when the newest operation was queued, the running operations with their paths and when a folder was last added to or removed from a selection.</summary>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The three values, or <see cref="HandlerFailed"/> carrying the first store failure worded for the user.</returns>
    public Task<Result<(Option<DateTimeOffset> LastQueued, IReadOnlyList<DashboardOperationView> Running, Option<DateTimeOffset> ScopeUpdated), IpcError>> ReadAsync(CancellationToken cancellationToken)
        => DashboardReader.Read(operations.LatestCreatedUtcAsync(cancellationToken), "operation queue")
            .BindAsync(lastQueued => DashboardReader.Read(operations.ListNewestAsync([OperationStatus.Running], int.MaxValue, cancellationToken), "operation queue")
                .BindAsync(runningOperations => DashboardReader.Read(journal.LatestAsync(DateTimeOffset.UnixEpoch, timeProvider.GetUtcNow().AddDays(1), scopeEvents, cancellationToken), "recent events")
                    .BindAsync(async Task<Result<(Option<DateTimeOffset> LastQueued, IReadOnlyList<DashboardOperationView> Running, Option<DateTimeOffset> ScopeUpdated), IpcError>> (scopeUpdated) =>
                        (await DashboardReader.Read(RunningAsync(runningOperations, cancellationToken), "running operations"))
                        .Map(running => (lastQueued, running, scopeUpdated)))));

    private Task<Result<IReadOnlyList<DashboardOperationView>, StoreError>> RunningAsync(IReadOnlyList<Operation> running, CancellationToken cancellationToken)
        => running.GroupBy(operation => operation.SyncJobId)
            .FoldAsync(ImmutableDictionary<ItemId, string>.Empty, async (found, job) => (await states.ReadAsync(job.Key, job.Select(operation => operation.ItemId).ToHashSet(), cancellationToken)).Map(read => found.SetItems(read.Select(state => KeyValuePair.Create(state.ItemId, state.PathOrEmpty)))))
            .BindAsync(found => Task.FromResult(Result.Success<IReadOnlyList<DashboardOperationView>, StoreError>([.. running.Select(operation => new DashboardOperationView(operation.Type.ToString(), found.GetValueOrDefault(operation.ItemId, string.Empty)))])));
}
