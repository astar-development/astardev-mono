using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IFileSearchStore.SearchAsync"/> looks for. The filters are combined with AND. The name comes from the user, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Name">Every word of this, split at white space, must appear in the file name in any order, ignoring case and accents. Empty matches every name.</param>
/// <param name="LargerThan">The size in bytes must be greater than this; <see langword="null"/> for no lower bound.</param>
/// <param name="SmallerThan">The size in bytes must be less than this; <see langword="null"/> for no upper bound.</param>
/// <param name="TermIds">The file must be linked to at least one of these terms, among the active ones, in each category they belong to: any term within a category, every category. Empty matches every file; a list naming no known term matches none.</param>
/// <param name="Sort">What the files are ordered by.</param>
/// <param name="Descending"><see langword="true"/> to reverse the order. Files with no category stay last when ordered by category.</param>
/// <param name="Skip">How many matching files to skip, in the chosen order.</param>
/// <param name="Take">The most files to return.</param>
/// <param name="Term">The file must be linked to an active term whose text holds this as whole words, ignoring case and accents. Empty matches every file.</param>
public sealed record FileSearchCriteria(string Name, long? LargerThan, long? SmallerThan, IReadOnlyList<TermId> TermIds, FileSearchSort Sort, bool Descending, int Skip, int Take, string Term = "")
{
    /// <summary>Whether <see cref="Name"/> is also looked for in the folders of the file's path, not only its name.</summary>
    public bool IncludeFolders { get; init; }

    /// <summary>Whether <see cref="Term"/> may match inside a word of a term, so "red" matches "Fred"; otherwise it matches whole words only.</summary>
    public bool TermInsideWords { get; init; }

    /// <summary>Only the files of this account; none for every account.</summary>
    public Option<AccountId> Account { get; init; } = Option.None<AccountId>();

    /// <summary>The file must have been modified at or after this time; none for no lower bound. The modified time is the local one when the file is stored on disk, otherwise the provider's.</summary>
    public Option<DateTimeOffset> ModifiedFrom { get; init; } = Option.None<DateTimeOffset>();

    /// <summary>The file must have been modified before this time; none for no upper bound.</summary>
    public Option<DateTimeOffset> ModifiedBefore { get; init; } = Option.None<DateTimeOffset>();

    /// <summary>The file name must end in a dot and one of these extensions, given in lower case without the dot, ignoring case. Empty matches every file.</summary>
    public IReadOnlyList<string> Extensions { get; init; } = [];

    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "FileSearchCriteria(redacted)";
}
