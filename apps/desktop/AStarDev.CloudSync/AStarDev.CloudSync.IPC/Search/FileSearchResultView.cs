namespace AStarDev.CloudSync.IPC;

/// <summary>One file a search found. Its paths and terms come from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="ItemId">The file's identity.</param>
/// <param name="Path">Where the file sits below the sync root, with <c>/</c> separators. Its last segment is the file name.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="Categories">The file's categories, in alphabetical order.</param>
/// <param name="AccountName">The display name of the account that holds the file.</param>
/// <param name="LocalPath">The absolute path of the file on this machine; <see langword="null"/> when it is not on disk.</param>
/// <param name="Term">The alphabetically first term of the file, leaving out one that only repeats its extension; <see langword="null"/> when there is none.</param>
public sealed record FileSearchResultView(Guid ItemId, string Path, long Size, IReadOnlyList<string> Categories, string AccountName, string? LocalPath, string? Term)
{
    /// <summary>Returns a redacted form, because the paths and terms come from the user's files.</summary>
    public override string ToString() => "FileSearchResultView(redacted)";
}
