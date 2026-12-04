using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>One count of the operation queue, shared by the queue, status and dashboard answers built from it.</summary>
/// <param name="Version">The <see cref="IDatabaseWrites.Version"/> from before the count. What is derived from the count is cached under it, so a write during or after the count is never hidden.</param>
/// <param name="ByJob">Operations in each status for each job, or why they could not be counted.</param>
internal sealed record QueueCounts(long Version, Result<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError> ByJob)
{
    /// <summary>The same count summed over every job.</summary>
    public Result<IReadOnlyDictionary<OperationStatus, int>, StoreError> ByStatus => ByJob.Map(OperationCounts.ByStatus);

    /// <summary>Counts the queue now.</summary>
    /// <param name="operations">The queue to count.</param>
    /// <param name="writes">Supplies the version of the count.</param>
    /// <param name="cancellationToken">Cancelling surfaces as <see cref="OperationCanceledException"/>.</param>
    /// <returns>The count with its version; a store failure is kept in <see cref="ByJob"/>.</returns>
    public static async Task<QueueCounts> ReadAsync(IOperationStore operations, IDatabaseWrites writes, CancellationToken cancellationToken)
    {
        var version = writes.Version;

        return new QueueCounts(version, await operations.CountByJobAndStatusAsync(cancellationToken));
    }
}
