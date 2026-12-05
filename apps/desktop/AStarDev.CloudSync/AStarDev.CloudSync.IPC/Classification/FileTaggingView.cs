namespace AStarDev.CloudSync.IPC;

/// <summary>What a <see cref="TagFilesByPath"/> did, answering <see cref="GetFileTagging"/>.</summary>
/// <param name="Files">One entry per path, in the order sent.</param>
public sealed record FileTaggingView(IReadOnlyList<PathTaggingView> Files);
