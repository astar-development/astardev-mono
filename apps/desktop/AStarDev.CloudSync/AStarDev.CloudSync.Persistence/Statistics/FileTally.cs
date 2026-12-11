using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Counts files one at a time for <see cref="FileStatisticsStore"/>, keeping only the totals and the largest files seen so far.</summary>
internal sealed class FileTally(FileStatisticsCriteria criteria)
{
    private readonly HashSet<string> extensionFilter = new(criteria.Extensions, StringComparer.Ordinal);
    private readonly long[] bandCounts = new long[criteria.SizeBandFloors.Count];
    private readonly long[] bandBytes = new long[criteria.SizeBandFloors.Count];
    private readonly long[] dayStarts = [.. criteria.DayStarts.Select(day => day.UtcTicks)];
    private readonly long[] dayCounts = new long[criteria.DayStarts.Count];
    private readonly Dictionary<string, (long Count, long Bytes)> extensions = new(StringComparer.Ordinal);
    private readonly PriorityQueue<(ItemId ItemId, long Size), (long Size, Guid Id)> largest = new(new LargerLast());

    /// <summary>How many files were counted.</summary>
    public long FileCount { get; private set; }

    /// <summary>Their total size in bytes.</summary>
    public long TotalBytes { get; private set; }

    /// <summary>How many were first seen at or after the start of today.</summary>
    public long NewToday { get; private set; }

    /// <summary>How many were first seen at or after the start of this week.</summary>
    public long NewThisWeek { get; private set; }

    /// <summary>How many were first seen at or after the start of this month.</summary>
    public long NewThisMonth { get; private set; }

    /// <summary>How many have no category.</summary>
    public long Uncategorised { get; private set; }

    /// <summary>Counts one file, unless it is stored nowhere (a negative size) or its extension is filtered out.</summary>
    public void Add(ItemId itemId, string name, long size, DateTimeOffset createdUtc, bool uncategorised)
    {
        if (size < 0) return;

        var extension = ExtensionOf(name);
        if (extensionFilter.Count > 0 && !extensionFilter.Contains(extension)) return;

        FileCount++;
        TotalBytes += size;
        if (createdUtc >= criteria.TodayStart) NewToday++;
        if (createdUtc >= criteria.WeekStart) NewThisWeek++;
        if (createdUtc >= criteria.MonthStart) NewThisMonth++;
        if (uncategorised) Uncategorised++;
        AddToDay(createdUtc);
        AddToBand(size);
        var (count, bytes) = extensions.GetValueOrDefault(extension);
        extensions[extension] = (count + 1, bytes + size);
        KeepIfLargest(itemId, size);
    }

    /// <summary>One count per size band floor, in the criteria's order.</summary>
    public IReadOnlyList<SizeBandCount> SizeBands() => [.. criteria.SizeBandFloors.Select((floor, index) => new SizeBandCount(floor, bandCounts[index], bandBytes[index]))];

    /// <summary>One count per day start, in the criteria's order.</summary>
    public IReadOnlyList<long> NewPerDay() => [.. dayCounts];

    /// <summary>One count per extension, most files first, then by extension.</summary>
    public IReadOnlyList<ExtensionCount> Extensions()
        => [.. extensions.OrderByDescending(pair => pair.Value.Count).ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new ExtensionCount(pair.Key, pair.Value.Count, pair.Value.Bytes))];

    /// <summary>The largest files, biggest first.</summary>
    public IReadOnlyList<(ItemId ItemId, long Size)> Largest() => [.. largest.UnorderedItems.Select(entry => entry.Element).OrderByDescending(file => file.Size).ThenBy(file => file.ItemId.Value)];

    /// <summary>The extension of a file name in lower case, without the dot; empty when it has none.</summary>
    public static string ExtensionOf(string name) => Path.GetExtension(name).TrimStart('.').ToLowerInvariant();

    private void AddToDay(DateTimeOffset createdUtc)
    {
        var found = Array.BinarySearch(dayStarts, createdUtc.UtcTicks);
        var day = found >= 0 ? found : ~found - 1;
        if (day >= 0) dayCounts[day]++;
    }

    private void AddToBand(long size)
    {
        for (var index = 0; index < bandCounts.Length; index++)
        {
            if (size < criteria.SizeBandFloors[index] && index < bandCounts.Length - 1) continue;

            bandCounts[index]++;
            bandBytes[index] += size;
            return;
        }
    }

    private void KeepIfLargest(ItemId itemId, long size)
    {
        if (criteria.LargestCount <= 0) return;

        var priority = (size, itemId.Value);
        if (largest.Count < criteria.LargestCount) largest.Enqueue((itemId, size), priority);
        else if (largest.TryPeek(out _, out var smallest) && new LargerLast().Compare(priority, smallest) > 0) largest.EnqueueDequeue((itemId, size), priority);
    }

    private sealed class LargerLast : IComparer<(long Size, Guid Id)>
    {
        public int Compare((long Size, Guid Id) x, (long Size, Guid Id) y)
        {
            var bySize = x.Size.CompareTo(y.Size);

            return bySize != 0 ? bySize : y.Id.CompareTo(x.Id);
        }
    }
}
