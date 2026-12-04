namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the groups of byte-identical files, per account, most wasted space first. The daemon finds them from stored sizes and hashes and reads no file.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the files cannot be read or the database is in recovery mode.
/// The filters are combined with AND; a group matches when any of its copies matches, and then keeps every copy. The name comes from the user, so <see cref="ToString"/> is redacted.
/// </summary>
/// <param name="Skip">How many groups to skip. Zero or more.</param>
/// <param name="Take">The most groups to return. At least one; the daemon returns at most 20.</param>
/// <param name="CopyTake">The most copies each group carries. At least one; the daemon returns at most 5. Read the rest with <see cref="GetDuplicateCopies"/>.</param>
/// <param name="Name">A copy's file name must contain this, ignoring case. Empty matches every name; the daemon reads at most 255 characters.</param>
/// <param name="MinimumSize">The size in bytes of each copy must be at least this; <see langword="null"/> for no lower bound.</param>
/// <param name="CategoryIds">A copy must be in at least one of these categories, as in <see cref="ClassificationCategoryView.Id"/>. <see langword="null"/> or empty matches every file.</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new GetDuplicateGroups(0, 20, 5), cancellationToken);
/// </code>
/// </example>
public sealed record GetDuplicateGroups(int Skip = 0, int Take = 20, int CopyTake = 5, string Name = "", long? MinimumSize = null, IReadOnlyList<Guid>? CategoryIds = null) : IQuery<DuplicateGroupsView>
{
    /// <summary>Returns a redacted form, because the name comes from the user.</summary>
    public override string ToString() => "GetDuplicateGroups(redacted)";
}
