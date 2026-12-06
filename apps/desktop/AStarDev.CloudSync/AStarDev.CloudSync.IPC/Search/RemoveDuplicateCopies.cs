namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon to move the chosen copies of duplicate groups to the desktop trash; the next sync then deletes them from the cloud. Just before, the daemon checks each group again: a group whose chosen copies would be every copy it holds, or whose chosen or kept copies no longer match its size
/// and hash, loses nothing.
/// A file that cannot be trashed stays in place; it is never deleted another way. One failure does not stop the others. Read what happened to each file with <see cref="GetDuplicateRemoval"/>.
/// Answered with a <see cref="CommandResult"/>: <see cref="CommandOutcome.Accepted"/> once every group was tried; <see cref="CommandOutcome.Rejected"/> in recovery mode or when this machine cannot trash files; <see cref="CommandOutcome.ValidationError"/> when a group names no copy.
/// </summary>
/// <param name="RemovalId">Chosen by the caller, new for every removal; it reads the result.</param>
/// <param name="Groups">The groups and the copies chosen in each.</param>
/// <example>
/// <code>
/// await client.SendAsync(new RemoveDuplicateCopies(removalId, [new DuplicateRemovalGroup(group.AccountId, group.Size, group.Hash, [copy.ItemId])]), cancellationToken);
/// </code>
/// </example>
public sealed record RemoveDuplicateCopies(Guid RemovalId, IReadOnlyList<DuplicateRemovalGroup> Groups) : ICommand;
