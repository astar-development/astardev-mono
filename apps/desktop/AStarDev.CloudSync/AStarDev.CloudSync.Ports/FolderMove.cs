using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>A remote folder rename or move whose local folder has not been moved yet.</summary>
/// <param name="Id">Orders the moves of a job; they must be carried out lowest first.</param>
/// <param name="From">Where the local folder still is.</param>
/// <param name="To">Where the provider now reports it, and where the index already places its items.</param>
public sealed record FolderMove(long Id, RelativePath From, RelativePath To);
