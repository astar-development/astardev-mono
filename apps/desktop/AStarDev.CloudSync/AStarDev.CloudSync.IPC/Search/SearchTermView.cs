namespace AStarDev.CloudSync.IPC;

/// <summary>One term a file search can filter by. The text can come from the user's file names, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Id">The term's identity, as sent in <see cref="SearchFiles.TermIds"/> and <see cref="GetDuplicateGroups.TermIds"/>.</param>
/// <param name="Text">The normalised term text.</param>
/// <param name="FileCount">How many files are linked to the term; at least one.</param>
public sealed record SearchTermView(Guid Id, string Text, int FileCount)
{
    /// <summary>Returns a redacted form, because the text can come from a user's file names.</summary>
    public override string ToString() => "SearchTermView(redacted)";
}
