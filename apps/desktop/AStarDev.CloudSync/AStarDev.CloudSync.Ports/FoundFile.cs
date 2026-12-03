using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>One file a search found. Its paths and terms come from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="ItemId">Our identity for the file.</param>
/// <param name="Path">Where the file sits below the job's local root.</param>
/// <param name="LocalRootPath">The job's local root.</param>
/// <param name="IsOnDisk">Whether the file was last observed on disk.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="AccountName">The display name of the account the file belongs to.</param>
/// <param name="Categories">The names of the categories of the file's active terms, in alphabetical order.</param>
/// <param name="Term">The alphabetically first active term of the file, leaving out a term that only repeats the file's extension.</param>
public sealed record FoundFile(ItemId ItemId, RelativePath Path, string LocalRootPath, bool IsOnDisk, long Size, string AccountName, IReadOnlyList<string> Categories, Option<string> Term)
{
    /// <summary>Returns a redacted form, because the paths and terms come from the user's files.</summary>
    public override string ToString() => "FoundFile(redacted)";
}
