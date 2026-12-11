namespace AStarDev.CloudSync.IPC;

/// <summary>The files whose size falls in one band.</summary>
/// <param name="MinimumBytes">The smallest size in the band, inclusive.</param>
/// <param name="MaximumBytes">The size the band stops below, exclusive; <see langword="null"/> for the largest band, which has no upper bound.</param>
/// <param name="FileCount">How many files fall in the band.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
public sealed record SizeBandView(long MinimumBytes, long? MaximumBytes, long FileCount, long TotalBytes);
