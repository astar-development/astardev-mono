using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The searchable values of one file, kept so search can filter, order and page 700,000 files through indexes. Database triggers write every row, so the application only reads it.</summary>
internal sealed class FileSearchEntity
{
    /// <summary>The file; deleting the item deletes the row.</summary>
    public ItemId ItemId { get; set; }

    /// <summary>The last segment of the item's path.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The size on disk, otherwise at the provider; negative when the file is stored in neither place.</summary>
    public long Size { get; set; }

    /// <summary>Whether no active term gives the file a category.</summary>
    public bool Uncategorised { get; set; }

    /// <summary>The alphabetically first category name of the file's active terms; empty when <see cref="Uncategorised"/>.</summary>
    public string Category { get; set; } = string.Empty;
}
