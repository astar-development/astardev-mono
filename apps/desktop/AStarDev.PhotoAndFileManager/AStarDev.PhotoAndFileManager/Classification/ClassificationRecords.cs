namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>A group of terms, such as <c>Colour</c>. Names are unique, ignoring case.</summary>
/// <param name="Id">The category's identity.</param>
/// <param name="Name">The name shown to the user.</param>
internal sealed record Category(Guid Id, string Name);

/// <summary>A word or phrase files are tagged with, such as <c>red</c>. Its text is unique within its category.</summary>
/// <param name="Id">The term's identity.</param>
/// <param name="Text">The text: trimmed, lower case and single spaced.</param>
/// <param name="CategoryId">The category that holds it.</param>
/// <param name="Source">Where it came from.</param>
/// <param name="Status">Whether it is in use.</param>
internal sealed record Term(Guid Id, string Text, Guid CategoryId, TermSource Source, TermStatus Status)
{
    /// <summary>Returns a redacted form, because a term can come from the user's file names.</summary>
    public override string ToString() => "Term(redacted)";
}

/// <summary>Where a term came from. The names are part of the export file.</summary>
internal enum TermSource
{
    /// <summary>The shipped seed.</summary>
    Seed,

    /// <summary>The user.</summary>
    User,

    /// <summary>Classification itself.</summary>
    Auto,

    /// <summary>A suggestion nobody accepted; it matches with low confidence.</summary>
    Suggested,

    /// <summary>Another program.</summary>
    External
}

/// <summary>Whether a term is in use. The names are part of the export file.</summary>
internal enum TermStatus
{
    /// <summary>Files are tagged with it.</summary>
    Active,

    /// <summary>Kept, but never matched or suggested.</summary>
    Ignored
}

/// <summary>Who tagged a file.</summary>
internal enum TagOrigin
{
    /// <summary>Classification; replaced whenever the file is classified again.</summary>
    Automatic,

    /// <summary>The user or another program; never changed by classification.</summary>
    User
}

/// <summary>A term on a file. Deleted with the file or the term.</summary>
internal sealed class FileTag
{
    /// <summary>The file, by <see cref="PhotoIndex.Photo.FileKey"/>.</summary>
    public long FileKey { get; set; }

    /// <summary>The term, by the number the database gave it.</summary>
    public long TermKey { get; set; }

    /// <summary>The term.</summary>
    public Term Term { get; set; } = null!;

    /// <summary>Who tagged the file.</summary>
    public TagOrigin Origin { get; set; }
}

/// <summary>How many files a term is on.</summary>
/// <param name="TermId">The term.</param>
/// <param name="Count">The files, of every kind.</param>
internal sealed record TermFileCount(Guid TermId, int Count);

/// <summary>A file to classify.</summary>
/// <param name="ItemId">CloudSync's item id.</param>
/// <param name="Path">Its path below the sync root, with <c>/</c> separators.</param>
internal sealed record ClassifiableFile(Guid ItemId, string Path)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => "ClassifiableFile(redacted)";
}

/// <summary>A file that has a term.</summary>
/// <param name="Path">Its path below the sync root, with <c>/</c> separators.</param>
/// <param name="AccountName">The account that holds it.</param>
internal sealed record TermFile(string Path, string AccountName)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => "TermFile(redacted)";
}

/// <summary>One page of the files that have a term.</summary>
/// <param name="Total">How many files have it in all.</param>
/// <param name="Files">The files of this page, by file name.</param>
internal sealed record TermFilesPage(int Total, IReadOnlyList<TermFile> Files);

/// <summary>The terms classification found for a file.</summary>
/// <param name="File">The file, with the path they were found from.</param>
/// <param name="TermIds">The terms.</param>
internal sealed record FileTerms(ClassifiableFile File, IReadOnlyList<Guid> TermIds);

/// <summary>A file named by its local path, and terms named by their category and text.</summary>
/// <param name="Path">The absolute local path.</param>
/// <param name="Terms">The terms; one with a blank category or text is skipped.</param>
internal sealed record PathTerms(string Path, IReadOnlyList<(string Category, string Text)> Terms)
{
    /// <summary>Returns a redacted form, because the path comes from the user's files.</summary>
    public override string ToString() => "PathTerms(redacted)";
}

/// <summary>A file in the index, and terms named by their category and text.</summary>
/// <param name="ItemId">CloudSync's item id.</param>
/// <param name="Terms">The terms; one with a blank category or text is skipped.</param>
internal sealed record ItemTerms(Guid ItemId, IReadOnlyList<(string Category, string Text)> Terms);

/// <summary>A finished reclassify.</summary>
/// <param name="CompletedUtc">When it finished.</param>
/// <param name="SeedVersion">The seed applied at that time; empty when there was none.</param>
internal sealed record ReclassifyRun(DateTimeOffset CompletedUtc, string SeedVersion);

/// <summary>Why a change to categories, terms or tags was refused or failed.</summary>
/// <param name="Reason">What went wrong.</param>
/// <param name="Detail">The name or text it was about, the database's message, or the localisation key of what is wrong with an import file.</param>
internal sealed record ClassificationError(ClassificationFailure Reason, string? Detail = null)
{
    /// <summary>Returns the reason only, because the detail can hold the user's text.</summary>
    public override string ToString() => $"ClassificationError({Reason})";
}

/// <summary>What went wrong with a change to categories, terms or tags.</summary>
internal enum ClassificationFailure
{
    /// <summary>The database could not be read or written.</summary>
    Storage,

    /// <summary>No category has that id.</summary>
    CategoryNotFound,

    /// <summary>Another category has that name.</summary>
    CategoryNameTaken,

    /// <summary>Nothing is left of the category's name once it is trimmed.</summary>
    CategoryNameEmpty,

    /// <summary>The category still holds terms.</summary>
    CategoryNotEmpty,

    /// <summary>No term has that id.</summary>
    TermNotFound,

    /// <summary>The category already has a term with that text.</summary>
    TermTaken,

    /// <summary>Nothing is left of the text once it is trimmed.</summary>
    TermTextEmpty,

    /// <summary>The file is not in the index.</summary>
    FileNotFound,

    /// <summary>The import file is invalid.</summary>
    InvalidImportFile
}
