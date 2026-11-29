namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Published while the initial crawl runs, at most a few times per second, and once more when a folder is finished. Delivered only to clients that called <see cref="IIpcClient.SubscribeAsync"/> and registered a handler.
/// The daemon counts; the UI only shows the numbers.
/// </summary>
/// <param name="SyncJobId">The job being crawled.</param>
/// <param name="RemoteRootId">The selected folder being crawled, as in <see cref="SyncScopeView.RemoteRootId"/>.</param>
/// <param name="ItemsIndexed">Items stored so far for the folder, including those stored before a restart.</param>
/// <param name="Phase">Whether the folder is being listed for the first time or having changes applied.</param>
/// <param name="ItemsTotal">Items the folder holds in all; <see langword="null"/> when the provider did not say.</param>
/// <param name="Completed"><see langword="true"/> on the last report for the folder, after which no more items are expected from it.</param>
/// <param name="AccountId">The account the job belongs to, set only on the <paramref name="Completed"/> report so the UI can name the account; <see langword="null"/> on every other report or when the job could not be read.</param>
/// <param name="FolderPath">Where the folder sits from the drive root, set only on the <paramref name="Completed"/> report; empty for a folder that covers the whole drive, <see langword="null"/> on every other report or when the folder could not be read.</param>
public sealed record CrawlProgressChanged(Guid SyncJobId, string RemoteRootId, long ItemsIndexed, bool Completed, CrawlPhase Phase = CrawlPhase.Crawling, long? ItemsTotal = null, Guid? AccountId = null, string? FolderPath = null) : IEvent;
