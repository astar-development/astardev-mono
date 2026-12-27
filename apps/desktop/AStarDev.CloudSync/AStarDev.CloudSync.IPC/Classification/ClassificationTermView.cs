namespace AStarDev.CloudSync.IPC;

/// <summary>One term. The text can come from the user's file names, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Id">The term's identity.</param>
/// <param name="Text">The normalised term text.</param>
/// <param name="CategoryId">The category the term belongs to, as in <see cref="ClassificationCategoryView.Id"/>.</param>
/// <param name="Source">Where the term came from: <c>Seed</c>, <c>User</c>, <c>Auto</c>, <c>Suggested</c> or <c>External</c>.</param>
/// <param name="Ignored">Whether the user ignored the term.</param>
public sealed record ClassificationTermView(Guid Id, string Text, Guid CategoryId, string Source, bool Ignored)
{
    /// <summary>Returns a redacted form, because the text can come from a user's file names.</summary>
    public override string ToString() => "ClassificationTermView(redacted)";
}
