namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the groups of byte-identical files, per account, most wasted space first. The daemon finds them from stored sizes and hashes and reads no file.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the files cannot be read or the database is in recovery mode.
/// </summary>
/// <param name="Skip">How many groups to skip. Zero or more.</param>
/// <param name="Take">The most groups to return. At least one; the daemon returns at most 20.</param>
/// <param name="CopyTake">The most copies each group carries. At least one; the daemon returns at most 5. Read the rest with <see cref="GetDuplicateCopies"/>.</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new GetDuplicateGroups(0, 20, 5), cancellationToken);
/// </code>
/// </example>
public sealed record GetDuplicateGroups(int Skip = 0, int Take = 20, int CopyTake = 5) : IQuery<DuplicateGroupsView>;
