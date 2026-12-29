using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Daemon;

/// <summary>What a remote id the user picked stands for.</summary>
/// <param name="Path">Where the folder or file sits from the drive root; empty text for the drive root.</param>
/// <param name="IsFile">True for a single file, false for a folder.</param>
internal sealed record ScopeTarget(RelativePath Path, bool IsFile);
