namespace AStarDev.CloudSync.IPC;

/// <summary>The files that share one extension.</summary>
/// <param name="Extension">The extension in lower case, without the dot; empty for files with no extension.</param>
/// <param name="FileCount">How many files have it.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
public sealed record FileTypeView(string Extension, long FileCount, long TotalBytes);
