namespace AStarDev.CloudSync.Ports;

/// <summary>What a file search is ordered by.</summary>
public enum FileSearchSort
{
    /// <summary>The file name, ignoring the case of ASCII letters.</summary>
    Name,

    /// <summary>The size in bytes.</summary>
    Size,

    /// <summary>The alphabetically first category name of the file, then the file name.</summary>
    Category
}
