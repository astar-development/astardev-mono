namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the groups of byte-identical files, per account, most wasted space first. The daemon finds them from stored sizes and hashes and reads no file.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the files cannot be read or the database is in recovery mode.
/// The filters are combined with AND; a group matches when any of its copies matches, and then keeps every copy. The name and term come from the user, so <see cref="ToString"/> is redacted.
/// </summary>
/// <param name="Skip">How many groups to skip. Zero or more.</param>
/// <param name="Take">The most groups to return. At least one; the daemon returns at most 20.</param>
/// <param name="CopyTake">The most copies each group carries. At least one; the daemon returns at most 5. Read the rest with <see cref="GetDuplicateCopies"/>.</param>
/// <param name="Name">Every word of this, split at white space, must appear in a copy's file name in any order, ignoring case and accents. Empty matches every name; the daemon reads at most 255 characters.</param>
/// <param name="MinimumSize">The size in bytes of each copy must be at least this; <see langword="null"/> for no lower bound.</param>
/// <param name="TermIds">A copy must be linked to at least one of these terms, as in <see cref="SearchTermView.Id"/>, in each category they belong to: any term within a category, every category. <see langword="null"/> or empty matches every file.</param>
/// <param name="SmallerThan">The size in bytes of each copy must be less than this; <see langword="null"/> for no upper bound.</param>
/// <param name="Term">A copy must be linked to an active classification term whose text holds this as whole words, ignoring case and accents. Empty matches every file; the daemon reads at most 255 characters.</param>
/// <param name="IncludeFolders"><see langword="true"/> to also look for the words of <paramref name="Name"/> in the folders of a copy's path.</param>
/// <param name="TermInsideWords"><see langword="true"/> to let <paramref name="Term"/> match inside a word of a term, so "red" matches "Fred".</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new GetDuplicateGroups(0, 20, 5), cancellationToken);
/// </code>
/// </example>
public sealed record GetDuplicateGroups(int Skip = 0, int Take = 20, int CopyTake = 5, string Name = "", long? MinimumSize = null, IReadOnlyList<Guid>? TermIds = null, long? SmallerThan = null, string Term = "", bool IncludeFolders = false, bool TermInsideWords = false) : IQuery<DuplicateGroupsView>
{
    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "GetDuplicateGroups(redacted)";
}
