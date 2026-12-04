using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>The file rows and baselines of one job, as <see cref="ItemNeighbourhood"/> reads them.</summary>
/// <param name="Items">The store of file rows.</param>
/// <param name="Known">The store of baselines.</param>
/// <param name="JobId">The job to read.</param>
internal sealed record JobItemStores(IItemStateStore Items, IKnownSnapshotStore Known, SyncJobId JobId);
