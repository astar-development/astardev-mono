using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Counts the stored files of every account. Folders are never counted, and neither is a file that is stored neither on disk nor at the provider.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IFileStatisticsStore
{
    /// <summary>Reads the statistics of the files that match the criteria.</summary>
    /// <param name="criteria">Which files to count, the period starts and the size bands.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The statistics. Fails only with <see cref="StorageFailed"/>.</returns>
    Task<Result<FileStatistics, StoreError>> ReadAsync(FileStatisticsCriteria criteria, CancellationToken cancellationToken);
}
