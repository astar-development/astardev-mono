using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>One of the largest files. Its path comes from the user's files, so <see cref="ToString"/> is redacted.</summary>
/// <param name="ItemId">Our identity for the file.</param>
/// <param name="Path">Where the file sits below its job's local root.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="AccountName">The display name of the account the file belongs to.</param>
public sealed record LargeFile(ItemId ItemId, RelativePath Path, long Size, string AccountName)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => "LargeFile(redacted)";
}
