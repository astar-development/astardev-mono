using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>
/// Reads what a <see cref="TagFiles"/> or an <see cref="UntagFiles"/> did to each path. Only the latest result is kept:
/// for an older one it fails with <see cref="HandlerFailed"/>, and the command can be sent again.
/// </summary>
/// <param name="RequestId">The id sent with the command.</param>
public sealed record GetTaggingResult(Guid RequestId) : IQuery<TaggingResult>;
