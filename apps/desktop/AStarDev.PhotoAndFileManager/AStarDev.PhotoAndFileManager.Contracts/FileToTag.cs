namespace AStarDev.PhotoAndFileManager.Contracts;

/// <summary>A file and the tags to put on it or remove from it.</summary>
/// <param name="Path">The file's absolute local path.</param>
/// <param name="Tags">The tags; one with a blank text or category is skipped.</param>
public sealed record FileToTag(string Path, IReadOnlyList<TagName> Tags)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => $"FileToTag({Tags.Count} tags)";
}
