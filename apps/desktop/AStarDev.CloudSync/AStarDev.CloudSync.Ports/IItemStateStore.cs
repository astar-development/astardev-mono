using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Read side of the item index for reconciliation. Failure is a <see cref="StoreError"/> value, never an exception;
/// cancellation is not a failure and propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IItemStateStore
{
    /// <summary>Lists the files of a job with their latest local and remote observation. Folders are not listed.</summary>
    /// <param name="jobId">The job whose items to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>One row per stored file, with the stored <see cref="LocalSnapshot.Identity"/> and <see cref="StoredItem.LastLocalIdentity"/>; empty when none; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, CancellationToken cancellationToken);

    /// <summary>Lists the ids of the files of a job without their snapshots, so a whole job can be walked a few files at a time. Folders are not listed.</summary>
    /// <param name="jobId">The job whose files to list.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>One id per stored file, the same files <see cref="ListAsync(SyncJobId, CancellationToken)"/> returns; empty when none; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<ItemId>, StoreError>> ListIdsAsync(SyncJobId jobId, CancellationToken cancellationToken);

    /// <summary>Lists only the given files of a job, each row exactly as the whole-job listing returns it, so describing a few items does not read the whole job.</summary>
    /// <param name="jobId">The job whose items to read.</param>
    /// <param name="itemIds">The items to read. An id that is not a file of the job is skipped.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>One row per requested file found; empty when none or when <paramref name="itemIds"/> is empty; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<ItemId> itemIds, CancellationToken cancellationToken);

    /// <summary>Lists the files of a job stored at any of the given paths, each row exactly as the whole-job listing returns it. Several rows can share one path, such as a remote row and a local-only row.</summary>
    /// <param name="jobId">The job whose items to read.</param>
    /// <param name="paths">The paths to read. A path with no file of the job is skipped.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>Every file found at the paths; empty when none or when <paramref name="paths"/> is empty; or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListAtPathsAsync(SyncJobId jobId, IReadOnlyCollection<RelativePath> paths, CancellationToken cancellationToken);

    /// <summary>
    /// Lists every file of a job that local rename detection may pair: a file with a baseline and no local copy on disk, and a file with no remote item, no baseline and a local copy on disk.
    /// It is a superset of the pairs a reconcile considers, because a row's own neighbours can still give it a local side.
    /// </summary>
    /// <param name="jobId">The job whose items to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The candidate files, each row exactly as the whole-job listing returns it; empty when none; or <see cref="StorageFailed"/>. After a mass local delete this holds every deleted file.</returns>
    Task<Result<IReadOnlyList<StoredItem>, StoreError>> ListRenameCandidatesAsync(SyncJobId jobId, CancellationToken cancellationToken);

    /// <summary>Whether the job has a file with a baseline and no local copy on disk, the missing side local rename detection needs. Without one, no new local file of the job can be a rename.</summary>
    /// <param name="jobId">The job whose items to look at.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>Whether such a file exists, <see langword="false"/> for an unknown job; or <see cref="StorageFailed"/>.</returns>
    Task<Result<bool, StoreError>> HasLocallyMissingAsync(SyncJobId jobId, CancellationToken cancellationToken);
}
