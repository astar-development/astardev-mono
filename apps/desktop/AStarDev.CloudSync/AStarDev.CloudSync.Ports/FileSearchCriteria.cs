using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IFileSearchStore.SearchAsync"/> looks for. The filters are combined with AND. The name comes from the user, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Name">The file name must contain this, ignoring case. Empty matches every name.</param>
/// <param name="LargerThan">The size in bytes must be greater than this; <see langword="null"/> for no lower bound.</param>
/// <param name="SmallerThan">The size in bytes must be less than this; <see langword="null"/> for no upper bound.</param>
/// <param name="TermIds">The file must be linked to at least one of these terms, among the active ones, in each category they belong to: any term within a category, every category. Empty matches every file; a list naming no known term matches none.</param>
/// <param name="Sort">What the files are ordered by.</param>
/// <param name="Descending"><see langword="true"/> to reverse the order. Files with no category stay last when ordered by category.</param>
/// <param name="Skip">How many matching files to skip, in the chosen order.</param>
/// <param name="Take">The most files to return.</param>
/// <param name="Term">The file must be linked to an active term whose text contains this, ignoring case. Empty matches every file.</param>
public sealed record FileSearchCriteria(string Name, long? LargerThan, long? SmallerThan, IReadOnlyList<TermId> TermIds, FileSearchSort Sort, bool Descending, int Skip, int Take, string Term = "")
{
    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "FileSearchCriteria(redacted)";
}
