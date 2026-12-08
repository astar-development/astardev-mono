namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>Operation counts by status.</summary>
/// <param name="Pending">Queued operations not yet started.</param>
/// <param name="Running">Operations executing now.</param>
/// <param name="Completed">Operations finished successfully.</param>
/// <param name="Failed">Operations that failed.</param>
internal sealed record QueueStatistics(long Pending, long Running, long Completed, long Failed);
