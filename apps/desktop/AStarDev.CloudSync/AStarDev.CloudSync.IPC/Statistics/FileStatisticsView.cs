namespace AStarDev.CloudSync.IPC;

/// <summary>Statistics about the stored files, answering <see cref="GetFileStatistics"/>.</summary>
/// <param name="FileCount">How many files there are.</param>
/// <param name="TotalBytes">Their total size in bytes.</param>
/// <param name="NewFiles">How many files were first seen today, this week and this month, in the daemon's local time.</param>
/// <param name="SizeBands">How many files fall in each size band, largest band first; every band is listed, even an empty one.</param>
/// <param name="LargestFiles">The largest files, biggest first.</param>
/// <param name="Types">How many files have each extension, most files first; at most 50 extensions, so the rest of <paramref name="FileCount"/> belongs to other types.</param>
/// <param name="Categories">How many files each classification category holds through the files' active terms, most files first. A file with terms in two categories counts in both.</param>
/// <param name="UncategorisedCount">How many files no active term gives a category.</param>
public sealed record FileStatisticsView(long FileCount, long TotalBytes, NewFilesView NewFiles, IReadOnlyList<SizeBandView> SizeBands, IReadOnlyList<LargestFileView> LargestFiles, IReadOnlyList<FileTypeView> Types, IReadOnlyList<CategoryCountView> Categories, long UncategorisedCount)
{
    /// <summary>How many files were first seen on each of the last 30 days, oldest first, ending today in the daemon's local time. Empty from a daemon that does not send them.</summary>
    public IReadOnlyList<DailyNewFilesView> NewFilesByDay { get; init; } = [];
}
