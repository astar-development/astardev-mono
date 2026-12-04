namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the copies of one duplicate group, in path order, so a large group is read in parts that fit a message.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the files cannot be read or the database is in recovery mode.
/// </summary>
/// <param name="AccountId">The group's <see cref="DuplicateGroupView.AccountId"/>.</param>
/// <param name="Size">The group's <see cref="DuplicateGroupView.Size"/>.</param>
/// <param name="Hash">The group's <see cref="DuplicateGroupView.Hash"/>.</param>
/// <param name="Skip">How many copies to skip. Zero or more.</param>
/// <param name="Take">The most copies to return. At least one; the daemon returns at most 100.</param>
public sealed record GetDuplicateCopies(Guid AccountId, long Size, string Hash, int Skip = 0, int Take = 100) : IQuery<DuplicateCopiesView>;
