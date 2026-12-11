namespace AStarDev.CloudSync.Ports;

/// <summary>One page of image files and removed items, answering <see cref="IImageFileStore.ListAsync"/>.</summary>
/// <param name="Entries">The files and removed items, together in the store's item id order.</param>
/// <param name="HasMore">Whether more entries follow the last one.</param>
/// <param name="ChangeCursor">The highest committed change number, read before the page; every later change gets a higher number.</param>
/// <param name="FullResyncRequired">Whether <see cref="ImageFileCriteria.SinceChange"/> is below what the store still remembers of removed items, or above any number it issued; the page is then empty.</param>
public sealed record ImageFileListing(IReadOnlyList<ImageFileEntry> Entries, bool HasMore, long ChangeCursor, bool FullResyncRequired);
