using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>
/// Where the items found by the initial crawl and the crawl's progress are kept between runs. Failure is a <see cref="StoreError"/> value, never an exception;
/// cancellation is not a failure and propagates as <see cref="OperationCanceledException"/>.
/// </summary>
public interface IItemIndexStore
{
    /// <summary>Reads how far the crawl of a scope has got.</summary>
    /// <param name="scope">The scope to look up.</param>
    /// <param name="cancellationToken">Cancelling abandons the read.</param>
    /// <returns>The checkpoint, <see cref="CrawlCheckpoint.None"/> when the scope was never crawled, or <see cref="StorageFailed"/>.</returns>
    Task<Result<CrawlCheckpoint, StoreError>> GetCheckpointAsync(SyncScope scope, CancellationToken cancellationToken);

    /// <summary>Stores one page of items and the checkpoint that goes with it, all or nothing.</summary>
    /// <param name="scope">The scope the items were listed under.</param>
    /// <param name="items">The page. An item already stored for the job, found by its <see cref="ProviderItem.RemoteItemId"/>, is updated instead of added twice, so storing a page again is safe. Each item is linked to its reported parent when that parent is stored for the job, and unlinked
    /// otherwise; the page that completes the scope, and the last page of a delta, also link items whose parent was stored after them.</param>
    /// <param name="checkpoint">The state to keep once the items are stored.</param>
    /// <param name="observedUtc">When the provider reported the items.</param>
    /// <param name="cancellationToken">Cancelling before the write completes stores neither the items nor the checkpoint.</param>
    /// <returns>Success, <see cref="SyncScopeNotFound"/> when the scope is not selected, or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> SavePageAsync(SyncScope scope, IReadOnlyList<ProviderItem> items, CrawlCheckpoint checkpoint, DateTimeOffset observedUtc, CancellationToken cancellationToken);

    /// <summary>Forgets how far the crawl of a scope got and its delta token, so the next crawl lists the scope again from the start. Stored items and snapshots stay.</summary>
    /// <param name="scope">The scope to reset; no other scope is touched.</param>
    /// <param name="cancellationToken">Cancelling before the write completes resets nothing.</param>
    /// <returns>Success, also when the scope had no checkpoint, so calling twice is safe; <see cref="SyncScopeNotFound"/> when the scope is not selected; or <see cref="StorageFailed"/>.</returns>
    Task<Result<Unit, StoreError>> ResetScopeAsync(SyncScope scope, CancellationToken cancellationToken);

    /// <summary>Applies one page of remote changes to the stored items and snapshots, and keeps the scope's new delta token, all or nothing.</summary>
    /// <param name="scope">The scope the changes were reported for.</param>
    /// <param name="changes">The page, applied in order. Created and modified items are added or updated by <see cref="ProviderChange.RemoteItemId"/> with a new remote snapshot; renamed items get their new path; a folder reported at a new path takes the paths of every item linked below it, and
    /// their baselines, with it, as do the scopes at or below it, and the local move is recorded in <see cref="IFolderMoveStore"/>; a deleted item, and every item linked below it by its reported parent, never by path, loses its remote side: a file observed on disk stays as a local-only item with
    /// its <c>Local</c> snapshot, no remote id, parent link or <c>Remote</c> snapshot, and every other item is removed with its snapshots, and the path of each removed folder is recorded in <see cref="IRemovedFolderStore"/>; baselines stay, so the planner decides each local delete or conflict
    /// without a new local scan. A file that is a scope of its own and is reported at a new path takes its scope, baseline and local file along in the same way. When <paramref name="scope"/> is a file and the page holds a file with another id, the scope follows that file from then on; when the file
    /// moved only because a folder above it did and a folder scope has yet to report that, nothing is stored, the token included, so the page is asked for again. A change for an unknown item is applied as far as it can be, so applying a page again is safe.</param>
    /// <param name="newToken">The token to keep once the changes are stored; <see langword="null"/> for a page that is not the last, which leaves the stored token as it is.</param>
    /// <param name="observedUtc">When the provider reported the changes.</param>
    /// <param name="cancellationToken">Cancelling before the write completes stores neither the changes nor the token.</param>
    /// <returns>Success, <see cref="SyncScopeNotFound"/> when the scope is not selected, or <see cref="StorageFailed"/>, in which case the old token is still stored.</returns>
    Task<Result<Unit, StoreError>> ApplyDeltaPageAsync(SyncScope scope, IReadOnlyList<ProviderChange> changes, DeltaToken? newToken, DateTimeOffset observedUtc, CancellationToken cancellationToken);
}
