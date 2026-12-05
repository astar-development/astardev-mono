namespace AStarDev.CloudSync.IPC;

/// <summary>The tags to attach to one file. Its path comes from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Path">The file's absolute local path. A relative path is outside every sync scope.</param>
/// <param name="Tags">The tags to attach; a tag with a blank text or category is skipped.</param>
public sealed record PathTags(string Path, IReadOnlyList<PathTag> Tags)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => $"PathTags({Tags.Count} tags)";
}
