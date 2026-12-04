using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>The stores a conflict is read from and settled in.</summary>
/// <param name="Conflicts">Holds the conflicts and their status.</param>
/// <param name="Jobs">Holds the job of a conflict.</param>
/// <param name="Items">Holds the file rows of the job.</param>
/// <param name="Known">Holds the baselines of the job.</param>
/// <param name="Operations">Holds the queued work that can keep an item busy.</param>
internal sealed record ConflictStores(IConflictStore Conflicts, ISyncJobStore Jobs, IItemStateStore Items, IKnownSnapshotStore Known, IOperationStore Operations);
