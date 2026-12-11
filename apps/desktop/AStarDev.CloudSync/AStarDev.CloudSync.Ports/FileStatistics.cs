namespace AStarDev.CloudSync.Ports;

/// <summary>Statistics about the files that match a <see cref="FileStatisticsCriteria"/>.</summary>
/// <param name="FileCount">How many files match.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
/// <param name="NewToday">How many were first seen at or after <see cref="FileStatisticsCriteria.TodayStart"/>.</param>
/// <param name="NewThisWeek">How many were first seen at or after <see cref="FileStatisticsCriteria.WeekStart"/>.</param>
/// <param name="NewThisMonth">How many were first seen at or after <see cref="FileStatisticsCriteria.MonthStart"/>.</param>
/// <param name="SizeBands">One count for each of <see cref="FileStatisticsCriteria.SizeBandFloors"/>, in the same order.</param>
/// <param name="LargestFiles">The largest files, biggest first.</param>
/// <param name="Extensions">One count for each extension, most files first, then by extension.</param>
/// <param name="Categories">One count for each category holding a matching file through an active term, most files first, then by name.</param>
/// <param name="Uncategorised">How many matching files no active term gives a category.</param>
public sealed record FileStatistics(
    long FileCount,
    long TotalBytes,
    long NewToday,
    long NewThisWeek,
    long NewThisMonth,
    IReadOnlyList<SizeBandCount> SizeBands,
    IReadOnlyList<LargeFile> LargestFiles,
    IReadOnlyList<ExtensionCount> Extensions,
    IReadOnlyList<CategoryCount> Categories,
    long Uncategorised)
{
    /// <summary>How many files were first seen on each of <see cref="FileStatisticsCriteria.DayStarts"/>, in the same order.</summary>
    public IReadOnlyList<long> NewPerDay { get; init; } = [];
}
