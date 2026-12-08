namespace AStarDev.CloudSync.Presentation.Search;

/// <summary>The unit a size filter is typed in. Each step is 1,024 times the one before.</summary>
internal enum SearchSizeUnit
{
    /// <summary>1,024 bytes.</summary>
    KiB = 1,

    /// <summary>1,024 KiB.</summary>
    MiB = 2,

    /// <summary>1,024 MiB.</summary>
    GiB = 3
}
