namespace AStarDev.PhotoAndFileManager.Search;

/// <summary>One category a file search can filter by, with its terms.</summary>
/// <param name="Id">The category's identity.</param>
/// <param name="Name">The name shown to the user.</param>
/// <param name="Terms">The category's active terms linked to at least one file, in text order.</param>
internal sealed record SearchCategoryView(Guid Id, string Name, IReadOnlyList<SearchTermView> Terms);

/// <summary>One term a file search can filter by. The text can come from the user's file names, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Id">The term's identity, as in <see cref="FileSearchCriteria.TermIds"/>.</param>
/// <param name="Text">The normalised term text.</param>
/// <param name="FileCount">How many files are linked to the term; at least one.</param>
internal sealed record SearchTermView(Guid Id, string Text, int FileCount)
{
    /// <summary>Returns a redacted form, because the text can come from a user's file names.</summary>
    public override string ToString() => "SearchTermView(redacted)";
}
