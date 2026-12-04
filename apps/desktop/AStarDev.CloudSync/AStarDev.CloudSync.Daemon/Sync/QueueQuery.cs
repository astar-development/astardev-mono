using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetQueue"/> from the <see cref="IOperationStore"/>, the job and account stores and the item state, and publishes <see cref="QueueChanged"/> when the answer changes.</summary>
internal sealed class QueueQuery(IOperationStore operations, OperationLookup lookup, IIpcServer server, IDatabaseWrites writes)
{
    private static readonly OperationStatus[] open = [OperationStatus.Pending, OperationStatus.Running];

    private readonly StoreReadCache<QueueView> reads = new(writes);
    private readonly Lock gate = new();
    private Option<QueueView> published = Option.None<QueueView>();

    /// <summary>Counts the operations in each status, counts each account's running operations against its limit, and lists the newest pending and running ones, at most <see cref="ApplicationConstants.QueueListLimit"/>, so one answer always fits an IPC frame however long the queue is.</summary>
    /// <returns>
    /// The queue, with dead-lettered operations counted as failed and an empty list when nothing waits or runs. An operation whose item or account the daemon no longer knows keeps an empty path or provider.
    /// <see cref="HandlerFailed"/> carries a store failure worded for the user. Cancellation propagates as <see cref="OperationCanceledException"/>.
    /// </returns>
    public async Task<Result<QueueView, IpcError>> HandleAsync(GetQueue query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await DescribeAsync(await QueueCounts.ReadAsync(operations, writes, cancellationToken), cancellationToken);
    }

    /// <summary>Publishes <see cref="QueueChanged"/> when the queue differs from the one published last. The first call always publishes. Reads nothing while no write was committed since the last read, since every value of the queue comes from the database.</summary>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure. Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(CancellationToken cancellationToken)
        => await PublishIfChangedAsync(await QueueCounts.ReadAsync(operations, writes, cancellationToken), cancellationToken);

    /// <summary>Like <see cref="PublishIfChangedAsync(CancellationToken)"/>, built from a count the caller already read.</summary>
    /// <param name="counts">The count of the queue to build from.</param>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>Success when nothing needed publishing or the event went out; otherwise the read or publish failure.</returns>
    public async Task<Result<Unit, IpcError>> PublishIfChangedAsync(QueueCounts counts, CancellationToken cancellationToken)
        => await reads.ReadAsync(counts.Version, token => DescribeAsync(counts, token), cancellationToken) switch
        {
            Ok<QueueView, IpcError> queue => HasChanged(queue.Value) ? await server.PublishAsync(new QueueChanged(queue.Value), cancellationToken) : new Ok<Unit, IpcError>(Unit.Instance),
            Fail<QueueView, IpcError> fail => new Fail<Unit, IpcError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private Task<Result<QueueView, IpcError>> DescribeAsync(QueueCounts counts, CancellationToken cancellationToken)
        => counts.ByJob
            .BindAsync(byJob => operations.ListNewestAsync(open, ApplicationConstants.QueueListLimit, cancellationToken)
                .BindAsync(newest => DescribeAsync(byJob, newest, cancellationToken)))
            .MapErrorAsync(Failure);

    private Task<Result<QueueView, StoreError>> DescribeAsync(IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>> byJob, IReadOnlyList<Operation> newest, CancellationToken cancellationToken)
    {
        var counts = OperationCounts.ByStatus(byJob);

        return lookup.ProvidersAsync(cancellationToken)
            .BindAsync(providerOf => lookup.ItemsAsync(newest, cancellationToken)
                .BindAsync(async Task<Result<QueueView, StoreError>> (stateOf) => (await lookup.RunningByAccountAsync(byJob, cancellationToken))
                    .Map(running => new QueueView(
                        Count(counts, OperationStatus.Pending),
                        Count(counts, OperationStatus.Running),
                        Count(counts, OperationStatus.Completed),
                        Count(counts, OperationStatus.Failed) + Count(counts, OperationStatus.DeadLetter),
                        [.. newest.Select(operation => ViewOf(operation, providerOf.GetValueOrDefault(operation.SyncJobId, string.Empty), stateOf.GetValueOrDefault(operation.ItemId)))],
                        running))));
    }

    private bool HasChanged(QueueView queue)
    {
        lock (gate)
        {
            if (published is Option<QueueView>.Some last && Same(last.Value, queue)) return false;

            published = Option.Some(queue);

            return true;
        }
    }

    private static bool Same(QueueView left, QueueView right)
        => left with { Operations = [], Accounts = [] } == right with { Operations = [], Accounts = [] } && left.Operations.SequenceEqual(right.Operations) && left.Accounts.SequenceEqual(right.Accounts);

    private static int Count(IReadOnlyDictionary<OperationStatus, int> counts, OperationStatus status) => counts.GetValueOrDefault(status);

    private static QueuedOperationView ViewOf(Operation operation, string provider, CanonicalItemState? state)
        => new(operation.Id.Value, provider, operation.Type.ToString(), operation.Status.ToString(), OperationLookup.PathOf(state), OperationLookup.SizeOf(state), operation.CreatedUtc);

    private static IpcError Failure(StoreError error) => new HandlerFailed(StoreErrorMessages.Describe(error, "read", "operation queue"));
}
