namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon what happened to each file of the removal sent under <paramref name="RemovalId"/>, once its <see cref="RemoveDuplicateCopies"/> was accepted. The daemon keeps the latest removal only.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when it no longer holds that removal.
/// </summary>
/// <param name="RemovalId">The id the removal was sent under.</param>
public sealed record GetDuplicateRemoval(Guid RemovalId) : IQuery<DuplicateRemovalView>;
