namespace AStarDev.CloudSync.IPC;

/// <summary>The copies of one duplicate group chosen for removal.</summary>
/// <param name="AccountId">The group's <see cref="DuplicateGroupView.AccountId"/>.</param>
/// <param name="Size">The group's <see cref="DuplicateGroupView.Size"/>.</param>
/// <param name="Hash">The group's <see cref="DuplicateGroupView.Hash"/>.</param>
/// <param name="ItemIds">The <see cref="DuplicateCopyView.ItemId"/> of each chosen copy; at least one copy of the group must stay unchosen.</param>
public sealed record DuplicateRemovalGroup(Guid AccountId, long Size, string Hash, IReadOnlyList<Guid> ItemIds);
