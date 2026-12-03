namespace AStarDev.CloudSync.UI.Search;

/// <summary>The unit a size filter is typed in. Each step is 1,024 times the one before.</summary>
internal enum SearchSizeUnit
{
    /// <summary>1,024 bytes.</summary>
    KB = 1,

    /// <summary>1,024 KB.</summary>
    MB = 2,

    /// <summary>1,024 MB.</summary>
    GB = 3
}
