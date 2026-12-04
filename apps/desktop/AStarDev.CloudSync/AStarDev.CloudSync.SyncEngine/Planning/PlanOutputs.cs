using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Where a plan puts its results.</summary>
/// <param name="Plans">Writes the work and conflicts of a page in one transaction.</param>
/// <param name="Conflicts">Counts the open conflicts for the gauge.</param>
/// <param name="ConflictEvents">Hears of every newly stored conflict.</param>
internal sealed record PlanOutputs(IPlanStore Plans, IConflictStore Conflicts, IConflictEventSink ConflictEvents);
