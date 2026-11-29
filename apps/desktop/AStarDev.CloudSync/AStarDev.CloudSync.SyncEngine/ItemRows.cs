using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>The stored file rows and baselines a canonical state is built from.</summary>
/// <param name="Items">The file rows, each as the item store lists it.</param>
/// <param name="Known">The baselines of the rows and of the items that once lived at their paths.</param>
internal sealed record ItemRows(IReadOnlyList<StoredItem> Items, IReadOnlyList<KnownEntry> Known);
