namespace AStarDev.CloudSync.IPC;

/// <summary>How many files the daemon first saw since the start of each period, in the daemon's local time. The periods overlap, so a file seen today counts in all three.</summary>
/// <param name="Today">Since midnight today.</param>
/// <param name="ThisWeek">Since midnight on Monday of this week.</param>
/// <param name="ThisMonth">Since midnight on the first day of this month.</param>
public sealed record NewFilesView(long Today, long ThisWeek, long ThisMonth);
