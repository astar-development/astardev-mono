namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>What a request did to each path.</summary>
/// <param name="Files">One entry per file sent, in the order sent.</param>
public sealed record TaggingResult(IReadOnlyList<TaggedPath> Files);

/// <summary>What happened to one path.</summary>
/// <param name="Path">The path as sent.</param>
/// <param name="Outcome">What happened.</param>
public sealed record TaggedPath(string Path, TaggingOutcome Outcome)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => $"TaggedPath({Outcome})";
}

/// <summary>What happened to one path of a request.</summary>
public enum TaggingOutcome
{
    /// <summary>The file has the tags, except those whose term the user ignored.</summary>
    Tagged,

    /// <summary>The file is not in the photo index, and may still get there; send it again later.</summary>
    NotYetKnown,

    /// <summary>The path lies outside every synced folder, so the file is never tagged; do not send it again.</summary>
    Outside,

    /// <summary>The file does not have the tags any more.</summary>
    Untagged
}
