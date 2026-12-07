using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IDuplicateStore.ListGroupsAsync"/> reads. The filters are combined with AND; a group matches when any of its copies matches, and then keeps every copy. The name and term come from the user, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Skip">How many groups to skip, most wasted space first.</param>
/// <param name="Take">The most groups to return.</param>
/// <param name="CopyTake">The most copies each group carries; the rest are read with <see cref="IDuplicateStore.ListCopiesAsync"/>.</param>
/// <param name="Name">A copy's file name must contain this, ignoring case. Empty matches every name.</param>
/// <param name="MinimumSize">The size in bytes of each copy must be at least this; <see langword="null"/> for no lower bound.</param>
/// <param name="TermIds">A copy must be linked to at least one of these terms, among the active ones, in each category they belong to: any term within a category, every category. <see langword="null"/> or empty matches every file; a list naming no known term matches none.</param>
/// <param name="SmallerThan">The size in bytes of each copy must be less than this; <see langword="null"/> for no upper bound.</param>
/// <param name="Term">A copy must be linked to an active term whose text contains this, ignoring case. Empty matches every file.</param>
public sealed record DuplicateCriteria(int Skip, int Take, int CopyTake, string Name = "", long? MinimumSize = null, IReadOnlyList<TermId>? TermIds = null, long? SmallerThan = null, string Term = "")
{
    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "DuplicateCriteria(redacted)";
}
