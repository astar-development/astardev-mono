namespace AStarDev.CloudSync.IPC;

/// <summary>One of the largest files.</summary>
/// <param name="ItemId">The daemon's identity for the file.</param>
/// <param name="Path">Where the file sits below its sync job's local root.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="AccountName">The display name of the account the file belongs to.</param>
public sealed record LargestFileView(Guid ItemId, string Path, long Size, string AccountName);
