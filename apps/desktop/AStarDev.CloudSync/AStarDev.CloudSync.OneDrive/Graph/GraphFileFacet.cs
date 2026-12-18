namespace AStarDev.CloudSync.OneDrive;

/// <summary>Marks a drive item as a file and carries the hashes Graph computed for its content.</summary>
/// <param name="Hashes">The content hashes; absent when Graph has not computed them.</param>
internal sealed record GraphFileFacet(GraphHashes? Hashes);
