namespace AStarDev.CloudSync.OneDrive;

/// <summary>The content hashes Graph reports for a file.</summary>
/// <param name="QuickXorHash">The base64 QuickXorHash of the content; absent when Graph did not send it.</param>
internal sealed record GraphHashes(string? QuickXorHash);
