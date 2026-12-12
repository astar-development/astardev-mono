using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The searchable values of one file, kept so search can filter, order and page 700,000 files through indexes. Database triggers write every row, so the application only reads it.</summary>
internal sealed class FileSearchEntity
{
    /// <summary>The file; deleting the item deletes the row.</summary>
    public ItemId ItemId { get; set; }

    /// <summary>The last segment of the item's path.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The item's path from the job root, name included, so a search can look in folder names without reading the items.</summary>
    public string Path { get; set; } = string.Empty;

    /// <summary>The size on disk, otherwise at the provider; negative when the file is stored in neither place.</summary>
    public long Size { get; set; }

    /// <summary>The account whose sync job holds the file.</summary>
    public AccountId AccountId { get; set; }

    /// <summary>When the file was last modified: locally when its size is read from disk, otherwise at the provider; the minimum when it is stored in neither place.</summary>
    public DateTimeOffset ModifiedUtc { get; set; }

    /// <summary>The lower-cased text after the last dot of <see cref="Name"/>; empty when the name has no dot.</summary>
    public string Extension { get; set; } = string.Empty;

    /// <summary>Whether no active term gives the file a category.</summary>
    public bool Uncategorised { get; set; }

    /// <summary>The alphabetically first category name of the file's active terms; empty when <see cref="Uncategorised"/>.</summary>
    public string Category { get; set; } = string.Empty;
}
