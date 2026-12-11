using AStarDev.CloudSync.Domain;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IFileStatisticsStore.ReadAsync"/> counts. The filters are combined with AND.</summary>
/// <param name="Account">Only count the files of this account; none counts every account.</param>
/// <param name="Extensions">Only count files with one of these extensions, in lower case and without the dot. Empty counts every file.</param>
/// <param name="TodayStart">Files first seen at or after this count as new today.</param>
/// <param name="WeekStart">Files first seen at or after this count as new this week.</param>
/// <param name="MonthStart">Files first seen at or after this count as new this month.</param>
/// <param name="SizeBandFloors">The smallest size of each size band, largest first; a file falls in the first band whose floor it reaches. The last floor should be 0 so every file falls in a band.</param>
/// <param name="LargestCount">How many of the largest files to list.</param>
public sealed record FileStatisticsCriteria(Option<AccountId> Account, IReadOnlyList<string> Extensions, DateTimeOffset TodayStart, DateTimeOffset WeekStart, DateTimeOffset MonthStart, IReadOnlyList<long> SizeBandFloors, int LargestCount)
{
    /// <summary>The start of each day to count new files for, oldest first; each day runs to the start of the next, and the last has no end. Empty counts no days.</summary>
    public IReadOnlyList<DateTimeOffset> DayStarts { get; init; } = [];
}
