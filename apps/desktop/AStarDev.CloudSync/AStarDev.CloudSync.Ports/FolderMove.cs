using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>A remote rename or move of a folder, or of a file selected on its own, whose local copy has not been moved yet.</summary>
/// <param name="Id">Orders the moves of a job; they must be carried out lowest first.</param>
/// <param name="From">Where the local folder or file still is.</param>
/// <param name="To">Where the provider now reports it, and where the index already places it.</param>
public sealed record FolderMove(long Id, RelativePath From, RelativePath To);
