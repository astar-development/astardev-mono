using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoAndFileManager.Classification.Copying;

// The requests of a CloudSync that still holds classifications, kept only for the one-time copy. A request goes over the wire under its type name, so these names must not change.

/// <summary>Asks CloudSync for its categories and one page of its terms, in text order.</summary>
/// <param name="Skip">How many terms to skip.</param>
/// <param name="Take">The most terms to return; CloudSync returns at most 500.</param>
internal sealed record GetClassificationTerms(int Skip = 0, int Take = 200) : IQuery<ClassificationTermsView>;

/// <summary>CloudSync's vocabulary, answering <see cref="GetClassificationTerms"/>.</summary>
/// <param name="Categories">Every category, in every reply.</param>
/// <param name="Terms">The page of terms, ignored ones included.</param>
/// <param name="Total">How many terms there are in all.</param>
internal sealed record ClassificationTermsView(IReadOnlyList<ClassificationCategoryView> Categories, IReadOnlyList<ClassificationTermView> Terms, int Total);

/// <summary>One of CloudSync's categories.</summary>
/// <param name="Id">The category's identity.</param>
/// <param name="Name">Its name.</param>
internal sealed record ClassificationCategoryView(Guid Id, string Name);

/// <summary>One of CloudSync's terms. The text can come from the user's file names, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Id">The term's identity.</param>
/// <param name="Text">The normalised term text.</param>
/// <param name="CategoryId">The category the term belongs to.</param>
/// <param name="Source">Where the term came from, as a <see cref="TermSource"/> name.</param>
/// <param name="Ignored">Whether the user ignored the term.</param>
internal sealed record ClassificationTermView(Guid Id, string Text, Guid CategoryId, string Source, bool Ignored)
{
    /// <summary>Returns a redacted form, because the text can come from a user's file names.</summary>
    public override string ToString() => "ClassificationTermView(redacted)";
}

/// <summary>Asks CloudSync for one page of the terms the user or another program linked to files, in item then term id order.</summary>
/// <param name="After">Start after this tag; <see langword="null"/> starts at the first.</param>
/// <param name="Take">The most tags to return; CloudSync returns at most 8,000, which fit one message.</param>
internal sealed record ListUserFileTags(UserFileTagView? After = null, int Take = 8000) : IQuery<UserFileTagsView>;

/// <summary>One page of user tags, answering <see cref="ListUserFileTags"/>.</summary>
/// <param name="Tags">The tags.</param>
/// <param name="HasMore">Whether more tags follow the last one.</param>
/// <param name="Total">How many user tags there are in all; only on the first page.</param>
internal sealed record UserFileTagsView(IReadOnlyList<UserFileTagView> Tags, bool HasMore, long? Total);

/// <summary>One term the user or another program linked to a file.</summary>
/// <param name="ItemId">The file.</param>
/// <param name="TermId">The term.</param>
internal sealed record UserFileTagView(Guid ItemId, Guid TermId);
