using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Answers <see cref="GetFileStatistics"/> from the <see cref="IFileStatisticsStore"/>, working out today, this week, this month and the last 30 days in the daemon's local time.</summary>
internal sealed class FileStatisticsQuery(IFileStatisticsStore store, TimeProvider timeProvider)
{
    private const int MaxLargest = 100;
    private const int MaxTypes = 50;
    private const int Days = 30;

    private static readonly long[] SizeBandFloors = [1_000_000_000, 100_000_000, 10_000_000, 1_000_000, 100_000, 0];

    private static readonly string[] ImageExtensions =
        ["jpg", "jpeg", "jpe", "jfif", "png", "gif", "webp", "bmp", "tif", "tiff", "heic", "heif", "avif", "jxl", "svg", "ico", "raw", "dng", "cr2", "cr3", "nef", "nrw", "arw", "srf", "sr2", "orf", "rw2", "raf", "pef", "srw", "x3f"];

    /// <summary>Reads the statistics.</summary>
    /// <returns>The statistics; a <see cref="GetFileStatistics.LargestCount"/> outside 0 to 100 is brought into that range, and at most 50 file types are listed. <see cref="HandlerFailed"/> carries the store's failure worded for the user.
    /// Cancellation propagates as <see cref="OperationCanceledException"/>.</returns>
    public async Task<Result<FileStatisticsView, IpcError>> HandleAsync(GetFileStatistics query, CancellationToken cancellationToken)
    {
        var zone = timeProvider.LocalTimeZone;
        var today = TimeZoneInfo.ConvertTime(timeProvider.GetUtcNow(), zone).Date;
        var days = Enumerable.Range(0, Days).Select(index => DateOnly.FromDateTime(today).AddDays(index - Days + 1)).ToArray();

        return await store.ReadAsync(Criteria(query, zone, today, days), cancellationToken) switch
        {
            Ok<FileStatistics, StoreError> statistics => new Ok<FileStatisticsView, IpcError>(View(statistics.Value, days)),
            Fail<FileStatistics, StoreError> fail => new Fail<FileStatisticsView, IpcError>(new HandlerFailed(StoreErrorMessages.Describe(fail.Error, "read", "file statistics"))),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    // The days run oldest first and end today.
    private static FileStatisticsCriteria Criteria(GetFileStatistics query, TimeZoneInfo zone, DateTime today, DateOnly[] days)
    {
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var account = query.AccountId is { } id ? Option.Some(new AccountId(id)) : Option.None<AccountId>();

        return new FileStatisticsCriteria(account, query.ImagesOnly ? ImageExtensions : [], Midnight(today, zone), Midnight(monday, zone), Midnight(new DateTime(today.Year, today.Month, 1), zone), SizeBandFloors,
            Math.Clamp(query.LargestCount, 0, MaxLargest))
        { DayStarts = [.. days.Select(day => Midnight(day.ToDateTime(TimeOnly.MinValue), zone))] };
    }

    private static DateTimeOffset Midnight(DateTime day, TimeZoneInfo zone) => new(day, zone.GetUtcOffset(day));

    private static FileStatisticsView View(FileStatistics statistics, DateOnly[] days)
        => new(statistics.FileCount, statistics.TotalBytes, new NewFilesView(statistics.NewToday, statistics.NewThisWeek, statistics.NewThisMonth),
            [.. statistics.SizeBands.Select((band, index) => new SizeBandView(band.Floor, index == 0 ? null : statistics.SizeBands[index - 1].Floor, band.FileCount, band.TotalBytes))],
            [.. statistics.LargestFiles.Select(file => new LargestFileView(file.ItemId.Value, file.Path.Value, file.Size, file.AccountName))],
            [.. statistics.Extensions.Take(MaxTypes).Select(extension => new FileTypeView(extension.Extension, extension.FileCount, extension.TotalBytes))],
            [.. statistics.Categories.Select(category => new CategoryCountView(category.Name, category.FileCount))],
            statistics.Uncategorised)
        { NewFilesByDay = [.. days.Zip(statistics.NewPerDay, (day, count) => new DailyNewFilesView(day, count))] };
}
