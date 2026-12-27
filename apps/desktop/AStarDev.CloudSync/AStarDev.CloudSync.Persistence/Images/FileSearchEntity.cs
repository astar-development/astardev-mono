using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The name and size of one file, kept so the file listing reads neither the path nor the snapshots of a file it leaves out. Database triggers write every row, so the application only reads it.</summary>
internal sealed class FileSearchEntity
{
    /// <summary>The file; deleting the item deletes the row.</summary>
    public ItemId ItemId { get; set; }

    /// <summary>The last segment of the item's path.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The size on disk, otherwise at the provider; negative when the file is stored in neither place.</summary>
    public long Size { get; set; }
}
