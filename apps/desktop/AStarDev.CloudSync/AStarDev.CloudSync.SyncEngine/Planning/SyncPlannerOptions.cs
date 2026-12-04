namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Settings of <see cref="SyncPlanner"/>.</summary>
/// <param name="PageSize">The most items planned and written at once.</param>
internal sealed record SyncPlannerOptions(int PageSize)
{
    /// <summary>The settings the engine runs with: pages of 500 items.</summary>
    public static SyncPlannerOptions Default { get; } = new(500);
}
