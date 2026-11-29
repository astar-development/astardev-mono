using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Persistence;

/// <summary>What one look at an item on one side showed, as <see cref="ItemSnapshotRows.Observe"/> records it.</summary>
/// <param name="Size">Content size in bytes, or <c>ILocalObservationStore.DeletedSize</c> when the item was gone.</param>
/// <param name="ModifiedUtc">Last-modified time of the content.</param>
/// <param name="Hash">The content hash, or none when it was not read.</param>
/// <param name="Identity">The filesystem identity, or none when the side has none.</param>
/// <param name="ObservedUtc">When the item was looked at.</param>
internal sealed record SnapshotObservation(long Size, DateTimeOffset ModifiedUtc, Option<string> Hash, Option<string> Identity, DateTimeOffset ObservedUtc);
