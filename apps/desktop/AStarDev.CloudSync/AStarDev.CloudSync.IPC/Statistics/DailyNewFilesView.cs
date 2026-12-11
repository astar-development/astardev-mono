namespace AStarDev.CloudSync.IPC;

/// <summary>How many files the daemon first saw on one day, in the daemon's local time.</summary>
/// <param name="Day">The local day.</param>
/// <param name="FileCount">How many files were first seen that day.</param>
public sealed record DailyNewFilesView(DateOnly Day, long FileCount);
