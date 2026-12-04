namespace AStarDev.CloudSync.IPC;

/// <summary>What a <see cref="RemoveDuplicateCopies"/> did, answering <see cref="GetDuplicateRemoval"/>.</summary>
/// <param name="Copies">One entry per chosen copy, in the order sent.</param>
public sealed record DuplicateRemovalView(IReadOnlyList<DuplicateCopyRemovalView> Copies);
