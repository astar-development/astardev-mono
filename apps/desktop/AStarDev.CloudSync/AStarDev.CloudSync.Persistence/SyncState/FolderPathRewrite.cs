using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The bounds of a folder's contents under binary ordering: every path below <c>p</c> lies in <c>[p/, p0)</c>.</summary>
internal readonly record struct FolderPathRewrite(string From, string To)
{
    public string Below => $"{From}/";

    public string Past => $"{From}0";

    /// <summary>How many characters SQLite's <c>substr</c> has to skip to keep the part of a path after <see cref="From"/>, counting code points as SQLite does.</summary>
    public int Suffix => From.EnumerateRunes().Count() + 1;

    public static FolderPathRewrite Of(RelativePath from, RelativePath to) => new(from.Value, to.Value);
}
