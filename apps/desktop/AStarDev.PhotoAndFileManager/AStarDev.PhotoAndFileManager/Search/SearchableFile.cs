using AStarDev.CloudSync.IPC;

namespace AStarDev.PhotoAndFileManager.Search;

/// <summary>
/// What search and the statistics need of one file, of any kind, in a narrow table, so half a million files are filtered, ordered and paged through indexes.
/// Database triggers write every row; the application only reads it.
/// </summary>
internal sealed class SearchableFile
{
    /// <summary>The file; deleting it deletes the row.</summary>
    public Guid ItemId { get; set; }

    /// <summary>The number the file's tags are stored under: <see cref="PhotoIndex.Photo.FileKey"/>.</summary>
    public long FileKey { get; set; }

    /// <summary>The last segment of <see cref="Path"/>.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The path below the sync root, so a search can look in folder names.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>The lower-cased text after the last dot of <see cref="Name"/>; empty when the name has no dot.</summary>
    public string Extension { get; set; } = string.Empty;

    /// <summary>Whether it is a photo, a video or another file.</summary>
    public FileKind Kind { get; set; }

    /// <summary>The size in bytes.</summary>
    public long Size { get; set; }

    /// <summary>The account that holds the file.</summary>
    public Guid AccountId { get; set; }

    /// <summary>When the file was last modified.</summary>
    public DateTimeOffset ModifiedUtc { get; set; }

    /// <summary>When CloudSync first saw the file.</summary>
    public DateTimeOffset FirstSeenUtc { get; set; }

    /// <summary>When the photo was taken, in local time; <see langword="null"/> when not known.</summary>
    public DateTime? DateTaken { get; set; }

    /// <summary>Whether no active term gives the file a category.</summary>
    public bool Uncategorised { get; set; }

    /// <summary>The alphabetically first category name of the file's active terms; empty when <see cref="Uncategorised"/>.</summary>
    public string Category { get; set; } = string.Empty;
}
