using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>A category of terms.</summary>
/// <param name="Id">Its identity.</param>
/// <param name="Name">Its name.</param>
public sealed record KeptCategory(Guid Id, string Name);

/// <summary>A term files were tagged with. The text can come from the user's file names, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Id">Its identity.</param>
/// <param name="Text">The normalised text.</param>
/// <param name="CategoryId">The category it belongs to.</param>
/// <param name="Source">Where it came from, as stored.</param>
/// <param name="Ignored">Whether the user ignored it.</param>
public sealed record KeptTerm(Guid Id, string Text, Guid CategoryId, string Source, bool Ignored)
{
    /// <summary>Returns a redacted form, because the text can come from a user's file names.</summary>
    public override string ToString() => "KeptTerm(redacted)";
}

/// <summary>One page of terms, answering <see cref="IKeptClassificationStore.ListTermsAsync"/>.</summary>
/// <param name="Categories">Every category, on every page.</param>
/// <param name="Terms">The terms.</param>
/// <param name="Total">How many terms every page together holds.</param>
public sealed record KeptTermsPage(IReadOnlyList<KeptCategory> Categories, IReadOnlyList<KeptTerm> Terms, int Total);

/// <summary>A term the user or another program put on a file.</summary>
/// <param name="ItemId">The file.</param>
/// <param name="TermId">The term.</param>
public sealed record KeptTag(ItemId ItemId, Guid TermId);

/// <summary>One page of user tags, answering <see cref="IKeptClassificationStore.ListUserTagsAsync"/>.</summary>
/// <param name="Tags">The tags.</param>
/// <param name="HasMore">Whether more follow the last one.</param>
/// <param name="Total">How many tags every page together holds; none except on the first page, because counting reads them all.</param>
public sealed record KeptTagsPage(IReadOnlyList<KeptTag> Tags, bool HasMore, Option<long> Total);
