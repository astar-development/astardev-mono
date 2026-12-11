namespace AStarDev.CloudSync.Ports;

/// <summary>The files in one size band.</summary>
/// <param name="Floor">The band's smallest size in bytes.</param>
/// <param name="FileCount">How many files fall in the band.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
public sealed record SizeBandCount(long Floor, long FileCount, long TotalBytes);
