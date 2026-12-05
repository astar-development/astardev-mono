namespace AStarDev.CloudSync.IPC;

/// <summary>What happened to one path of a tagging. Its path comes from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Path">The path as sent.</param>
/// <param name="Outcome">Whether the file was tagged, and why not when it was not.</param>
public sealed record PathTaggingView(string Path, PathTaggingOutcome Outcome)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => $"PathTaggingView({Outcome})";
}
