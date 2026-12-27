namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>Statistics about the indexed files.</summary>
/// <param name="FileCount">How many files there are.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
/// <param name="NewFiles">How many files were first seen today, this week and this month in local time.</param>
/// <param name="SizeBands">How many files fall in each size band, largest band first; every band is listed, even an empty one.</param>
/// <param name="LargestFiles">The largest files, biggest first.</param>
/// <param name="Types">How many files have each extension, most files first; at most 50 extensions, so the rest of <paramref name="FileCount"/> belongs to other types.</param>
/// <param name="Categories">How many files each classification category holds through the files' active terms, most files first. A file with terms in two categories counts in both.</param>
/// <param name="UncategorisedCount">How many files no active term gives a category.</param>
internal sealed record FileStatisticsView(long FileCount, long TotalBytes, NewFilesView NewFiles, IReadOnlyList<SizeBandView> SizeBands, IReadOnlyList<LargestFileView> LargestFiles, IReadOnlyList<FileTypeView> Types, IReadOnlyList<CategoryCountView> Categories, long UncategorisedCount)
{
    /// <summary>How many files were first seen on each of the last 30 days, oldest first, ending today in local time.</summary>
    public IReadOnlyList<DailyNewFilesView> NewFilesByDay { get; init; } = [];
}

/// <summary>How many files CloudSync first saw since the start of each period in local time. The periods overlap, so a file seen today counts in all three.</summary>
/// <param name="Today">Since midnight today.</param>
/// <param name="ThisWeek">Since midnight on Monday of this week.</param>
/// <param name="ThisMonth">Since midnight on the first day of this month.</param>
internal sealed record NewFilesView(long Today, long ThisWeek, long ThisMonth);

/// <summary>How many files CloudSync first saw on one day in local time.</summary>
/// <param name="Day">The local day.</param>
/// <param name="FileCount">How many files were first seen that day.</param>
internal sealed record DailyNewFilesView(DateOnly Day, long FileCount);

/// <summary>The files whose size falls in one band.</summary>
/// <param name="MinimumBytes">The smallest size in the band, inclusive.</param>
/// <param name="MaximumBytes">The size the band stops below, exclusive; <see langword="null"/> for the largest band, which has no upper bound.</param>
/// <param name="FileCount">How many files fall in the band.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
internal sealed record SizeBandView(long MinimumBytes, long? MaximumBytes, long FileCount, long TotalBytes);

/// <summary>One of the largest files.</summary>
/// <param name="ItemId">CloudSync's identity for the file.</param>
/// <param name="Path">Where the file sits below its sync job's local root.</param>
/// <param name="Size">The size in bytes on disk when the file is there, otherwise at the provider.</param>
/// <param name="AccountName">The display name of the account the file belongs to.</param>
internal sealed record LargestFileView(Guid ItemId, string Path, long Size, string AccountName);

/// <summary>The files that share one extension.</summary>
/// <param name="Extension">The extension in lower case, without the dot; empty for files with no extension.</param>
/// <param name="FileCount">How many files have it.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
internal sealed record FileTypeView(string Extension, long FileCount, long TotalBytes);

/// <summary>How many files one classification category holds.</summary>
/// <param name="Name">The category's name.</param>
/// <param name="FileCount">How many files have at least one active term in the category.</param>
internal sealed record CategoryCountView(string Name, long FileCount);
