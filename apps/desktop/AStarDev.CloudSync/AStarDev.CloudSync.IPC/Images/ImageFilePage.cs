namespace AStarDev.CloudSync.IPC;

/// <summary>One page of image files, answering <see cref="ListImageFiles"/>.</summary>
/// <param name="Files">The files, in item id order.</param>
/// <param name="RemovedItemIds">The items removed, or no longer stored anywhere, after <see cref="ListImageFiles.SinceChange"/>, within this page's item id range; always empty when no cursor was given.
/// An id here may belong to an item that was never an image, so a client ignores ids it does not know.</param>
/// <param name="NextAfterItemId">The <see cref="ListImageFiles.AfterItemId"/> of the next page; <see langword="null"/> on the last page.</param>
/// <param name="ChangeCursor">The daemon's highest committed change number, read before this page was read. Keep the first page's value and pass it as the next listing's <see cref="ListImageFiles.SinceChange"/>:
/// any change committed after it gets a higher number, so nothing is missed, and a change seen twice is harmless.</param>
/// <param name="FullResyncRequired"><see langword="true"/> when <see cref="ListImageFiles.SinceChange"/> is older than the removed items the daemon still remembers (about 30 days) or is not one it issued; the page is then empty, and the client lists every file again without a cursor.</param>
public sealed record ImageFilePage(IReadOnlyList<ImageFileView> Files, IReadOnlyList<Guid> RemovedItemIds, Guid? NextAfterItemId, long ChangeCursor, bool FullResyncRequired);
