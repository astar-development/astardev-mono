using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// The folders remote deletes removed from the index whose local folders still have to be dealt with. <see cref="IItemIndexStore.ApplyDeltaPageAsync"/> records them in the transaction that removes their rows, so they survive a restart.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IRemovedFolderStore
{
    /// <summary>Lists the recorded folders of a job with what is known about each now.</summary>
    /// <param name="syncJobId">The job whose folders to list.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The folders in no particular order, empty when none is recorded, or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<RemovedFolder>, StoreError>> ListAsync(SyncJobId syncJobId, CancellationToken cancellationToken);

    /// <summary>Drops records. A path with no record is ignored, so calling twice is safe.</summary>
    /// <param name="syncJobId">The job the folders belong to.</param>
    /// <param name="paths">The recorded paths to drop.</param>
    /// <param name="cancellationToken">Cancelling before the write completes drops nothing.</param>
    /// <returns>Success, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> ForgetAsync(SyncJobId syncJobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken);
}
