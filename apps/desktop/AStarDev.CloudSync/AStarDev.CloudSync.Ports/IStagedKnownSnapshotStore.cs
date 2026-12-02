using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>Discards a staged baseline when its queued operation is no longer applicable.</summary>
public interface IStagedKnownSnapshotStore
{
    /// <summary>Removes the staged baseline for an operation without changing the committed baseline.</summary>
    /// <param name="operationId">The operation whose staged baseline is no longer valid.</param>
    /// <param name="cancellationToken">Cancelling abandons the discard.</param>
    /// <returns>Success, including when no staged baseline exists, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> DiscardAsync(OperationId operationId, CancellationToken cancellationToken);
}
