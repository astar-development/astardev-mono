using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>A folder a remote delete removed from the index and whose local folder has not been dealt with yet.</summary>
/// <param name="Path">The folder's path when it was deleted.</param>
/// <param name="HasUnfinishedWork">Whether a pending, running or dead-lettered operation, or an open or deferred conflict, belongs to an item at or below the folder.</param>
/// <param name="IsRemoteFolderAgain">Whether a remote folder is indexed at the path now.</param>
public sealed record RemovedFolder(RelativePath Path, bool HasUnfinishedWork, bool IsRemoteFolderAgain);
