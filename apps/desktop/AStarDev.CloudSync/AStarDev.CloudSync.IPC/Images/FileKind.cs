namespace AStarDev.CloudSync.IPC;

/// <summary>What a listed file is, decided by the daemon from its extension.</summary>
public enum FileKind
{
    /// <summary>A file <see cref="GetFileStatistics.ImagesOnly"/> counts.</summary>
    Image,

    /// <summary>A file whose extension is in <see cref="VideoExtensions.All"/>.</summary>
    Video,

    /// <summary>Any other file.</summary>
    Other
}
