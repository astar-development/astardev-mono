using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Lists the stored image files in item id order, a page at a time, for a client that keeps its own index of them, such as the photo and file manager.
/// Every change to a file, its snapshots or its term links gets a higher change number, and removed items are remembered for <see cref="RemovedItemRetentionDays"/> days, so a client can catch up with what changed since its last cursor.
/// Failure is a <see cref="StoreError"/> value, never an exception; cancellation propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IImageFileStore
{
    /// <summary>How many days a removed item is remembered. A cursor older than the removed items still remembered asks the client to read every file again.</summary>
    public const int RemovedItemRetentionDays = 30;

    /// <summary>Reads one page of the image files, with the removed items when <see cref="ImageFileCriteria.SinceChange"/> is given.</summary>
    /// <param name="criteria">Where the page starts, what counts as changed, which extensions are images and how many entries to read.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The page. Fails only with <see cref="StorageFailed"/>.</returns>
    Task<Result<ImageFileListing, StoreError>> ListAsync(ImageFileCriteria criteria, CancellationToken cancellationToken);
}
