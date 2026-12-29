using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// The durable operation queue. Failure is a <see cref="StoreError"/> value, never an exception; cancellation is not a failure and propagates as <see cref="OperationCanceledException"/>.
/// Claims are atomic, so callers on any thread may claim at once without running two operations for one item.
/// Age (<see cref="Operation.CreatedUtc"/>) is kept to the full tick and read back as UTC, so operations of one priority come back oldest first even when created one tick apart; only equal ages tie, in no set order.
/// </summary>
public interface IOperationStore
{
    /// <summary>Stores a new operation so it can be claimed.</summary>
    /// <param name="operation">The operation, normally <see cref="OperationStatus.Pending"/>. Its identity must not be stored already.</param>
    /// <param name="cancellationToken">Cancelling before the write completes stores nothing.</param>
    /// <returns>Success, <see cref="SyncJobNotFound"/> when the job is not stored, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> EnqueueAsync(Operation operation, CancellationToken cancellationToken);

    /// <summary>Claims up to <paramref name="limit"/> pending operations, marking each <see cref="OperationStatus.Running"/> and counting an attempt.</summary>
    /// <param name="nowUtc">Operations whose next attempt time is later than this are not due and are skipped.</param>
    /// <param name="limit">The most operations to claim. Zero or less claims none.</param>
    /// <param name="cancellationToken">Cancelling stops claiming; operations already claimed stay running.</param>
    /// <returns>
    /// The claimed operations in claim order: the account with the fewest running operations first, so accounts take turns and none starves the others, then priority, then age.
    /// An item that already has a running operation is skipped, so the list holds at most one operation per item,
    /// and an account already running its <c>MaxConcurrentOperations</c> is skipped, so its limit holds however many workers claim at once.
    /// Empty when nothing is due. <see cref="StorageFailed"/> on a database failure.
    /// </returns>
    Task<Result<IReadOnlyList<Operation>, StoreError>> ClaimNextAsync(DateTimeOffset nowUtc, int limit, CancellationToken cancellationToken);

    /// <summary>Marks a running operation <see cref="OperationStatus.Completed"/>, which frees its item for the next operation, and records now as its <see cref="Operation.FinishedUtc"/>.</summary>
    /// <param name="id">The operation to complete.</param>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the operation running.</param>
    /// <returns>Success, <see cref="OperationNotRunning"/> when it is missing or not running, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> CompleteAsync(OperationId id, CancellationToken cancellationToken);

    /// <summary>Records a failed attempt of a running operation and frees its item.</summary>
    /// <param name="id">The operation that failed.</param>
    /// <param name="error">Why it failed; kept as <see cref="Operation.LastError"/>.</param>
    /// <param name="retryAtUtc">When to try again, which puts the operation back to <see cref="OperationStatus.Pending"/>; <see langword="null"/> gives up, makes it <see cref="OperationStatus.DeadLetter"/> and records now as its <see cref="Operation.FinishedUtc"/>.</param>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the operation running.</param>
    /// <returns>Success, <see cref="OperationNotRunning"/> when it is missing or not running, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> FailAsync(OperationId id, string error, DateTimeOffset? retryAtUtc, CancellationToken cancellationToken);

    /// <summary>
    /// Puts a running operation the provider rate-limited back to <see cref="OperationStatus.Pending"/> without using up an attempt, and holds back every pending operation of the same account until <paramref name="retryAtUtc"/>,
    /// because providers throttle per account and calling during the wait lengthens it. Operations already due later keep their time. Both changes are written together.
    /// </summary>
    /// <param name="id">The operation that was rate-limited.</param>
    /// <param name="error">Why it was held back; kept as <see cref="Operation.LastError"/>.</param>
    /// <param name="retryAtUtc">The earliest time any operation of the account may run again.</param>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the operation running and the account untouched.</param>
    /// <returns>Success, <see cref="OperationNotRunning"/> when it is missing or not running, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> ThrottleAsync(OperationId id, string error, DateTimeOffset retryAtUtc, CancellationToken cancellationToken);

    /// <summary>Reads one page of the operations that gave up after their retries and are waiting for a decision.</summary>
    /// <param name="skip">How many operations to pass over, in claim order. Zero or more.</param>
    /// <param name="take">The most operations to return. At least one.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page of <see cref="OperationStatus.DeadLetter"/> operations in claim order (priority, then age) with how many there are in all; an empty page with a total of zero when there are none. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<Page<Operation>, StoreError>> ListDeadLettersAsync(int skip, int take, CancellationToken cancellationToken);

    /// <summary>Puts a dead-lettered operation back to <see cref="OperationStatus.Pending"/> with its attempts reset to zero and its <see cref="Operation.FinishedUtc"/> cleared, so it is claimed again. Its last error is kept until the next failure replaces it.</summary>
    /// <param name="id">The operation to requeue.</param>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the operation dead-lettered.</param>
    /// <returns>Success, <see cref="OperationNotDeadLettered"/> when it is missing or in another status, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> RequeueDeadLetterAsync(OperationId id, CancellationToken cancellationToken);

    /// <summary>Deletes a dead-lettered operation and the baseline staged for it, so it is never run and no longer listed.</summary>
    /// <param name="id">The operation to drop.</param>
    /// <param name="cancellationToken">Cancelling before the write completes leaves the operation dead-lettered.</param>
    /// <returns>Success, <see cref="OperationNotDeadLettered"/> when it is missing or in another status, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> DiscardDeadLetterAsync(OperationId id, CancellationToken cancellationToken);

    /// <summary>Lists every stored operation whatever its status.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The operations in claim order (priority, then age), or <see cref="StorageFailed"/>.</returns>
    Task<Result<IReadOnlyList<Operation>, StoreError>> ListAsync(CancellationToken cancellationToken);

    /// <summary>Lists the operations of one job in the given statuses, so the planner reads only the work that can still hold an item instead of every operation ever stored.</summary>
    /// <param name="jobId">The job whose operations to list. A job with none, or one that is not stored, lists nothing.</param>
    /// <param name="statuses">The statuses to keep. Empty lists nothing.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The matching operations in claim order (priority, then age); empty when none matches. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<IReadOnlyList<Operation>, StoreError>> ListAsync(SyncJobId jobId, IReadOnlyCollection<OperationStatus> statuses, CancellationToken cancellationToken);

    /// <summary>Lists the items that have an operation of one job in the given statuses, so the planner learns which items are busy without reading the operations.</summary>
    /// <param name="jobId">The job whose operations to look at. A job with none, or one that is not stored, lists nothing.</param>
    /// <param name="statuses">The statuses to keep. Empty lists nothing.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>Each matching item once, in no set order; empty when none matches. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<IReadOnlyList<ItemId>, StoreError>> ListItemIdsAsync(SyncJobId jobId, IReadOnlyCollection<OperationStatus> statuses, CancellationToken cancellationToken);

    /// <summary>Tells whether a job has any stored operation, whatever its status.</summary>
    /// <param name="jobId">The job to look for.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns><see langword="false"/> also for a job that is not stored. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<bool, StoreError>> HasAnyAsync(SyncJobId jobId, CancellationToken cancellationToken);

    /// <summary>Lists the newest operations in the given statuses, so a view of the queue or the dashboard reads only the rows it shows instead of every operation ever stored.</summary>
    /// <param name="statuses">The statuses to keep. Empty lists nothing.</param>
    /// <param name="take">The most operations to return. Zero or less returns none.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The operations newest first by <see cref="Operation.CreatedUtc"/>, then in priority order; empty when none matches. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<IReadOnlyList<Operation>, StoreError>> ListNewestAsync(IReadOnlyCollection<OperationStatus> statuses, int take, CancellationToken cancellationToken);

    /// <summary>Tells when the most recently queued operation was created, so a caller needing only that time reads no operation.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The latest <see cref="Operation.CreatedUtc"/> of any stored operation; none when nothing is stored. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<Option<DateTimeOffset>, StoreError>> LatestCreatedUtcAsync(CancellationToken cancellationToken);

    /// <summary>Lists the most recently finished operations in the given statuses, so the history reads only the rows it shows. An operation with no <see cref="Operation.FinishedUtc"/> is placed by its <see cref="Operation.CreatedUtc"/>.</summary>
    /// <param name="statuses">The statuses to keep. Empty lists nothing.</param>
    /// <param name="pathText">
    /// Empty keeps every operation. Otherwise keeps those whose item's path contains this text, ignoring case as <see cref="StringComparison.OrdinalIgnoreCase"/> does, with every character taken literally.
    /// The path is the one stored for the file while it is seen on disk or by the provider, else the path of its baseline; an item with neither matches nothing.
    /// </param>
    /// <param name="take">The most operations to return. Zero or less returns none.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The operations newest first by that time, then in priority order; empty when none matches. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<IReadOnlyList<Operation>, StoreError>> ListLatestFinishedAsync(IReadOnlyCollection<OperationStatus> statuses, string pathText, int take, CancellationToken cancellationToken);

    /// <summary>Does what <see cref="RequeueDeadLetterAsync"/> does to every dead-lettered operation, in one transaction, only when there are exactly <paramref name="expectedTotal"/> of them.</summary>
    /// <param name="expectedTotal">How many dead-lettered operations the caller expects.</param>
    /// <param name="cancellationToken">Cancelling before the commit leaves every operation dead-lettered.</param>
    /// <returns>Success, <see cref="DeadLetterCountChanged"/> when the number differs, or <see cref="StorageFailed"/>. A failure changes nothing.</returns>
    Task<Result<Unit, StoreError>> RequeueAllDeadLettersAsync(int expectedTotal, CancellationToken cancellationToken);

    /// <summary>Does what <see cref="DiscardDeadLetterAsync"/> does to every dead-lettered operation, in one transaction, only when there are exactly <paramref name="expectedTotal"/> of them.</summary>
    /// <param name="expectedTotal">How many dead-lettered operations the caller expects.</param>
    /// <param name="cancellationToken">Cancelling before the commit leaves every operation dead-lettered.</param>
    /// <returns>Success, <see cref="DeadLetterCountChanged"/> when the number differs, or <see cref="StorageFailed"/>. A failure changes nothing.</returns>
    Task<Result<Unit, StoreError>> DiscardAllDeadLettersAsync(int expectedTotal, CancellationToken cancellationToken);

    /// <summary>Puts every operation left <see cref="OperationStatus.Running"/> back to <see cref="OperationStatus.Pending"/> for the daemon to run again after a restart. The attempt already counted stays counted and the next attempt time is kept, which is already past because the operation was
    /// claimed.</summary>
    /// <param name="reason">Kept as <see cref="Operation.LastError"/> of each requeued operation.</param>
    /// <param name="cancellationToken">Cancelling before the write completes requeues nothing.</param>
    /// <returns>How many operations were requeued, zero when none was running, or <see cref="StorageFailed"/>.</returns>
    Task<Result<int, StoreError>> RequeueRunningAsync(string reason, CancellationToken cancellationToken);

    /// <summary>Counts the stored operations of each status.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The count per status; a status with no operation is absent. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<IReadOnlyDictionary<OperationStatus, int>, StoreError>> CountByStatusAsync(CancellationToken cancellationToken);

    /// <summary>Counts the stored operations of each job by status, so per-account figures need no read of the operations themselves.</summary>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The counts per status for every job that has an operation; a job with none, or a status with none, is absent. <see cref="StorageFailed"/> on a database failure.</returns>
    Task<Result<IReadOnlyDictionary<SyncJobId, IReadOnlyDictionary<OperationStatus, int>>, StoreError>> CountByJobAndStatusAsync(CancellationToken cancellationToken);

    /// <summary>Deletes the <see cref="OperationStatus.Completed"/> operations created before <paramref name="createdBeforeUtc"/>, so finished work does not pile up for ever. Pending, running, failed and dead-lettered operations are never deleted. Safe to call again; a second call deletes nothing
    /// new.</summary>
    /// <param name="createdBeforeUtc">Completed operations created strictly before this time are deleted.</param>
    /// <param name="cancellationToken">Cancelling before the write completes deletes nothing.</param>
    /// <returns>How many operations were deleted, zero when none was old enough, or <see cref="StorageFailed"/>.</returns>
    Task<Result<int, StoreError>> PruneCompletedAsync(DateTimeOffset createdBeforeUtc, CancellationToken cancellationToken);
}
