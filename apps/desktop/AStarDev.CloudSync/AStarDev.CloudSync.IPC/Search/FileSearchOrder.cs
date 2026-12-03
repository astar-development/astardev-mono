namespace AStarDev.CloudSync.IPC;

/// <summary>What <see cref="SearchFiles"/> orders the files by.</summary>
public enum FileSearchOrder
{
    /// <summary>The file name.</summary>
    Name,

    /// <summary>The size in bytes.</summary>
    Size,

    /// <summary>The alphabetically first category name, then the file name.</summary>
    Category
}
