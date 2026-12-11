namespace AStarDev.CloudSync.Ports;

/// <summary>The files that share one extension.</summary>
/// <param name="Extension">The extension in lower case, without the dot; empty for files with none.</param>
/// <param name="FileCount">How many files have it.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
public sealed record ExtensionCount(string Extension, long FileCount, long TotalBytes);
