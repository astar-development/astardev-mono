using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Searches the stored files of every account. Folders are never returned, and neither is a file that is stored neither on disk nor at the provider.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IFileSearchStore
{
    /// <summary>Reads one page of the files that match every given filter, in the chosen order.</summary>
    /// <param name="criteria">The filters, order and page.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page and how many files match in all. Fails only with <see cref="StorageFailed"/>.</returns>
    Task<Result<FileSearchPage, StoreError>> SearchAsync(FileSearchCriteria criteria, CancellationToken cancellationToken);
}
