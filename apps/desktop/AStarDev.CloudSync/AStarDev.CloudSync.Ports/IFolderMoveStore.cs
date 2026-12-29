using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// The local folder moves remote renames still owe. <see cref="IItemIndexStore.ApplyDeltaPageAsync"/> records them in the transaction that rewrites the paths, so they survive a restart; while a job has one, <see cref="IOperationStore"/> claims none of its operations.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IFolderMoveStore
{
    /// <summary>Lists the moves a job still owes.</summary>
    /// <param name="syncJobId">The job whose moves to list.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The moves, none when nothing is owed, or <see cref="StorageFailed"/>.</returns>
    Task<Result<PendingFolderMoves, StoreError>> ListAsync(SyncJobId syncJobId, CancellationToken cancellationToken);

    /// <summary>Drops a move once the disk has it, and moves along the rows recorded on disk that are still placed at or under <see cref="FolderMove.From"/>, such as local-only files, with their baselines.</summary>
    /// <param name="syncJobId">The job the move belongs to.</param>
    /// <param name="move">The move that was carried out. Completing it twice is safe.</param>
    /// <param name="cancellationToken">Cancelling before the write completes changes nothing.</param>
    /// <returns>Success, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> CompleteAsync(SyncJobId syncJobId, FolderMove move, CancellationToken cancellationToken);
}
