using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>Removes queued work that no longer belongs to a selected sync scope.</summary>
public interface IOperationQueuePruner
{
    /// <summary>Deletes pending operations for the files at or below a path in one job, with their staged baselines, in one transaction. Running and completed operations are kept.</summary>
    /// <param name="jobId">The job whose operations to inspect.</param>
    /// <param name="subtree">The folder path to stop synchronising, including its descendants.</param>
    /// <param name="cancellationToken">Cancelling before the write completes deletes nothing.</param>
    /// <returns>How many pending operations were deleted, or <see cref="StorageFailed"/>.</returns>
    Task<Result<int, StoreError>> DiscardPendingInSubtreeAsync(SyncJobId jobId, RelativePath subtree, CancellationToken cancellationToken);
}
