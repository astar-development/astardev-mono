namespace AStarDev.CloudSync.IPC;

/// <summary>One listed file. Its paths come from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="ItemId">The daemon's identity for the file.</param>
/// <param name="AccountId">The account that holds the file.</param>
/// <param name="AccountName">The display name of that account.</param>
/// <param name="RelativePath">Where the file sits below its sync root, with <c>/</c> separators.</param>
/// <param name="LocalPath">The absolute path of the file on this machine; <see langword="null"/> when it is not on disk.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="LocalHash">The QuickXorHash last read from disk, in base64; <see langword="null"/> when the file is not on disk or was not hashed yet.</param>
/// <param name="ModifiedUtc">When the file was last modified, on disk when it is there, otherwise at the provider.</param>
/// <param name="FirstSeenUtc">When the daemon first saw the file.</param>
/// <param name="TermIds">The file's active classification terms.</param>
public sealed record ImageFileView(Guid ItemId, Guid AccountId, string AccountName, string RelativePath, string? LocalPath, long Size, string? LocalHash, DateTimeOffset ModifiedUtc, DateTimeOffset FirstSeenUtc, IReadOnlyList<Guid> TermIds)
{
    /// <summary>The names of the categories of the file's active terms, such as <c>Photo</c> or <c>Document</c>, each once. Empty from a daemon that does not send them.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The text of the file's active terms in the <c>Place</c> category, matched from its path, such as <c>paris</c>. Empty from a daemon that does not send them.</summary>
    public IReadOnlyList<string> Places { get; init; } = [];

    /// <summary>Whether the file is an image, a video or another file. <see cref="FileKind.Image"/> from a daemon that does not send it.</summary>
    public FileKind Kind { get; init; }

    /// <summary>Returns a redacted form, because the paths come from the user's files.</summary>
    public override string ToString() => "ImageFileView(redacted)";
}
