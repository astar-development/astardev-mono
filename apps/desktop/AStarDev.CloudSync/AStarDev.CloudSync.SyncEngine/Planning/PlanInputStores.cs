using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>The stores a plan reads: the job, what it covers, what it holds and what is already queued.</summary>
/// <param name="Jobs">Holds the job being planned.</param>
/// <param name="Scopes">Holds the scopes that limit the plan.</param>
/// <param name="Items">Holds the file rows.</param>
/// <param name="Known">Holds the baselines.</param>
/// <param name="Operations">Holds the queued work that keeps an item busy.</param>
internal sealed record PlanInputStores(ISyncJobStore Jobs, ISyncScopeStore Scopes, IItemStateStore Items, IKnownSnapshotStore Known, IOperationStore Operations);
