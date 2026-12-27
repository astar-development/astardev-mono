using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.PhotoIndex;

namespace AStarDev.PhotoManager.Search;

/// <summary>What a search orders the files by.</summary>
internal enum FileSearchSort
{
    /// <summary>The file name.</summary>
    Name,

    /// <summary>The size.</summary>
    Size,

    /// <summary>When the file was last modified.</summary>
    Modified,

    /// <summary>The alphabetically first category name, then the file name; files without a category come last in either direction.</summary>
    Category
}

/// <summary>The filters of a search, combined with AND, and its order. Each filter left out matches every file.</summary>
/// <param name="Name">Every word of this must appear in the file name, in any order, ignoring case and accents.</param>
/// <param name="Term">An active term of the file must hold this, ignoring case and accents.</param>
/// <param name="IncludeFolders">Whether the words of <paramref name="Name"/> are also looked for in folder names.</param>
/// <param name="TermInsideWords">Whether <paramref name="Term"/> may match inside a word.</param>
/// <param name="PhotosOnly">Whether only photos are found.</param>
/// <param name="AccountId">The account that holds the file.</param>
/// <param name="SmallestSize">The smallest size in bytes, included.</param>
/// <param name="LargestSize">The largest size in bytes, included.</param>
/// <param name="ModifiedFrom">The file was modified at or after this.</param>
/// <param name="ModifiedBefore">The file was modified before this.</param>
/// <param name="TakenFrom">The photo was taken at or after this, in local time.</param>
/// <param name="TakenBefore">The photo was taken before this, in local time.</param>
/// <param name="Sort">What the files are ordered by.</param>
/// <param name="Descending">Whether the order is reversed.</param>
internal sealed record FileSearchCriteria(
    string Name = "",
    string Term = "",
    bool IncludeFolders = false,
    bool TermInsideWords = false,
    bool PhotosOnly = true,
    Guid? AccountId = null,
    long? SmallestSize = null,
    long? LargestSize = null,
    DateTimeOffset? ModifiedFrom = null,
    DateTimeOffset? ModifiedBefore = null,
    DateTime? TakenFrom = null,
    DateTime? TakenBefore = null,
    FileSearchSort Sort = FileSearchSort.Name,
    bool Descending = false)
{
    /// <summary>The chosen terms: any term of a category matches, and every category must match.</summary>
    public IReadOnlyList<Guid> TermIds { get; init; } = [];

    /// <summary>Returns a redacted form, because the name and term come from the user.</summary>
    public override string ToString() => "FileSearchCriteria(redacted)";
}

/// <summary>One file a search found.</summary>
/// <param name="Photo">Its row in the index, whatever kind of file it is.</param>
/// <param name="Mark">What the user said about it; <see langword="null"/> when nothing.</param>
/// <param name="Categories">The categories of its active terms, in alphabetical order.</param>
internal sealed record FoundFile(Photo Photo, PhotoMark? Mark, IReadOnlyList<string> Categories);

/// <summary>One page of a search.</summary>
/// <param name="Files">The files, in the chosen order.</param>
/// <param name="Total">How many files match in all; <see langword="null"/> when that is not known.</param>
/// <param name="NextSkip">What to skip to read the next page.</param>
/// <param name="HasMore">Whether more files may follow.</param>
internal sealed record FileSearchPage(IReadOnlyList<FoundFile> Files, int? Total, int NextSkip, bool HasMore);

/// <summary>The accounts and terms a search can filter by.</summary>
/// <param name="Accounts">Every account, by name.</param>
/// <param name="Categories">Each category with an active term on a file, by name, with those terms and how many files have them.</param>
internal sealed record SearchOptions(IReadOnlyList<AccountOption> Accounts, IReadOnlyList<SearchCategoryView> Categories);

/// <summary>Finds files. A failure is a message ready to show to the user.</summary>
internal interface IFileSearch
{
    /// <summary>The orders it can put the files in.</summary>
    IReadOnlyList<FileSearchSort> Sorts { get; }

    /// <summary>Reads the accounts and terms to filter by.</summary>
    Task<Result<SearchOptions, string>> OptionsAsync(CancellationToken cancellationToken);

    /// <summary>Reads one page of the files that match every filter.</summary>
    /// <param name="criteria">The filters and the order.</param>
    /// <param name="skip">Zero, or <see cref="FileSearchPage.NextSkip"/> of the page before.</param>
    /// <param name="take">How many files to return.</param>
    Task<Result<FileSearchPage, string>> SearchAsync(FileSearchCriteria criteria, int skip, int take, CancellationToken cancellationToken);
}
