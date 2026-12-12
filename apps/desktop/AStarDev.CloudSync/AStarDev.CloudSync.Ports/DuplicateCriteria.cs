using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IDuplicateStore.ListGroupsAsync"/> reads. The filters are combined with AND; a group matches when any of its copies matches, and then keeps every copy. The name and term come from the user, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Skip">How many groups to skip, most wasted space first.</param>
/// <param name="Take">The most groups to return.</param>
/// <param name="CopyTake">The most copies each group carries; the rest are read with <see cref="IDuplicateStore.ListCopiesAsync"/>.</param>
/// <param name="Name">Every word of this, split at white space, must appear in a copy's file name in any order, ignoring case and accents. Empty matches every name.</param>
/// <param name="MinimumSize">The size in bytes of each copy must be at least this; <see langword="null"/> for no lower bound.</param>
/// <param name="TermIds">A copy must be linked to at least one of these terms, among the active ones, in each category they belong to: any term within a category, every category. <see langword="null"/> or empty matches every file; a list naming no known term matches none.</param>
/// <param name="SmallerThan">The size in bytes of each copy must be less than this; <see langword="null"/> for no upper bound.</param>
/// <param name="Term">A copy must be linked to an active term whose text holds this as whole words, ignoring case and accents. Empty matches every file.</param>
/// <param name="IncludeFolders">Whether <paramref name="Name"/> is also looked for in the folders of a copy's path.</param>
/// <param name="TermInsideWords">Whether <paramref name="Term"/> may match inside a word of a term, so "red" matches "Fred".</param>
public sealed record DuplicateCriteria(int Skip, int Take, int CopyTake, string Name = "", long? MinimumSize = null, IReadOnlyList<TermId>? TermIds = null, long? SmallerThan = null, string Term = "", bool IncludeFolders = false, bool TermInsideWords = false)
{
    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "DuplicateCriteria(redacted)";
}
