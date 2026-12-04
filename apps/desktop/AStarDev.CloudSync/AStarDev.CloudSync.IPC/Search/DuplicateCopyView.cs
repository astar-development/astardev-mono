namespace AStarDev.CloudSync.IPC;

/// <summary>One copy in a duplicate group. Its paths and terms come from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="ItemId">The file's identity.</param>
/// <param name="Path">Where the file sits below the sync root, with <c>/</c> separators. Its last segment is the file name.</param>
/// <param name="LocalPath">The absolute path of the file on this machine.</param>
/// <param name="Categories">The file's categories, in alphabetical order.</param>
/// <param name="Term">The alphabetically first term of the file, leaving out one that only repeats its extension; <see langword="null"/> when there is none.</param>
public sealed record DuplicateCopyView(Guid ItemId, string Path, string LocalPath, IReadOnlyList<string> Categories, string? Term)
{
    /// <summary>Returns a redacted form, because the paths and terms come from the user's files.</summary>
    public override string ToString() => "DuplicateCopyView(redacted)";
}
