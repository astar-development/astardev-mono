using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Finds byte-identical files from the stored local size and content hash, reading no file. A group is two or more files on disk in one account with equal size and hash; empty and unhashed files are left out, and one absolute path reached through two jobs counts once.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IDuplicateStore
{
    /// <summary>Reads one page of the duplicate groups, most wasted space first, each with the first page of its copies in path order.</summary>
    /// <param name="criteria">The page of groups and how many copies each carries.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page, the totals of every group and the count of unhashed files. Fails only with <see cref="StorageFailed"/>.</returns>
    Task<Result<DuplicateGroupsPage, StoreError>> ListGroupsAsync(DuplicateCriteria criteria, CancellationToken cancellationToken);

    /// <summary>Reads one page of the copies of one group, in path order.</summary>
    /// <param name="key">The group.</param>
    /// <param name="skip">How many copies to skip.</param>
    /// <param name="take">The most copies to return.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The copies and how many the group holds; empty when the group is gone. Fails only with <see cref="StorageFailed"/>.</returns>
    Task<Result<Page<DuplicateCopy>, StoreError>> ListCopiesAsync(DuplicateGroupKey key, int skip, int take, CancellationToken cancellationToken);
}
