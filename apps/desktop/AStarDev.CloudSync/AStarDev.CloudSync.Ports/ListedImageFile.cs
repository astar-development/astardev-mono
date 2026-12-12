using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>One image file of an <see cref="ImageFileListing"/>. Its paths come from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="AccountId">The account the file belongs to.</param>
/// <param name="AccountName">The display name of that account.</param>
/// <param name="Path">Where the file sits below the job's local root.</param>
/// <param name="LocalRootPath">The job's local root.</param>
/// <param name="IsOnDisk">Whether the file was last observed on disk.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="LocalHash">The content hash last read from disk; none when the file is not on disk or was not hashed.</param>
/// <param name="ModifiedUtc">When the file was last modified, on disk when it is there, otherwise at the provider.</param>
/// <param name="FirstSeenUtc">When the file was first seen.</param>
/// <param name="TermIds">The file's active classification terms.</param>
public sealed record ListedImageFile(
    AccountId AccountId,
    string AccountName,
    RelativePath Path,
    string LocalRootPath,
    bool IsOnDisk,
    long Size,
    Option<string> LocalHash,
    DateTimeOffset ModifiedUtc,
    DateTimeOffset FirstSeenUtc,
    IReadOnlyList<TermId> TermIds)
{
    /// <summary>The names of the categories of the file's active terms, in ordinal order, each once.</summary>
    public IReadOnlyList<string> Categories { get; init; } = [];

    /// <summary>The text of the file's active terms in the <c>Place</c> category, in ordinal order.</summary>
    public IReadOnlyList<string> Places { get; init; } = [];

    /// <summary>Returns a redacted form, because the paths come from the user's files.</summary>
    public override string ToString() => "ListedImageFile(redacted)";
}
