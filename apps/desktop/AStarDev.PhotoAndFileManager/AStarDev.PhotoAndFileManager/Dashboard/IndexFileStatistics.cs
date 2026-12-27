using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Search;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>Works out the figures from the photo and file manager's own index, so the dashboard works while CloudSync is stopped. Days, weeks and months start at local midnight.</summary>
/// <param name="database">The photo index.</param>
/// <param name="localisation">The texts.</param>
/// <param name="time">Gives today and the local time zone.</param>
internal sealed class IndexFileStatistics(PhotoDatabase database, LocalisationService localisation, TimeProvider time) : IFileStatistics
{
    private const int MaxTypes = 50;
    private const int Days = 30;

    private static readonly long[] BandFloors = [1_000_000_000, 100_000_000, 10_000_000, 1_000_000, 100_000, 0];

    /// <inheritdoc/>
    public async Task<Result<DashboardFigures, string>> ReadAsync(Guid? accountId, bool photosOnly, int largestCount, CancellationToken cancellationToken)
        // SQLite blocks the thread it runs on, and the screen asks from the UI thread.
        => (await Task.Run(() => database.ReadAsync(async (context, token) =>
            {
                var files = context.SearchableFiles.AsNoTracking();
                if (accountId is { } account) files = files.Where(file => file.AccountId == account);
                if (photosOnly) files = files.Where(file => file.Kind == FileKind.Image);

                return new DashboardFigures(await IndexFileSearch.AccountsAsync(context, token), await StatisticsAsync(context, files, largestCount, token));
            }, cancellationToken), cancellationToken))
            .MapError(reason => localisation.Format(PhotoManagerText.StatisticsFailed, ("reason", reason)));

    private async Task<FileStatisticsView> StatisticsAsync(PhotoIndexDbContext context, IQueryable<SearchableFile> files, int largestCount, CancellationToken cancellationToken)
    {
        var types = await files.GroupBy(file => file.Extension).Select(group => new FileTypeView(group.Key, group.LongCount(), group.Sum(file => file.Size))).ToListAsync(cancellationToken);
        var (newFiles, days) = await NewFilesAsync(files, cancellationToken);
        var largest = await (from file in files.OrderByDescending(file => file.Size).ThenByDescending(file => file.ItemId).Take(largestCount)
                             join photo in context.Photos.IgnoreQueryFilters() on file.ItemId equals photo.ItemId
                             select new LargestFileView(file.ItemId, file.Path, file.Size, photo.AccountName)).ToListAsync(cancellationToken);

        return new FileStatisticsView(types.Sum(type => type.FileCount), types.Sum(type => type.TotalBytes), newFiles, await SizeBandsAsync(files, cancellationToken), [.. largest.OrderByDescending(file => file.Size)],
            [.. types.OrderByDescending(type => type.FileCount).ThenBy(type => type.Extension, StringComparer.Ordinal).Take(MaxTypes)], await CategoriesAsync(context, files, cancellationToken),
            await files.LongCountAsync(file => file.Uncategorised, cancellationToken))
        { NewFilesByDay = days };
    }

    private async Task<(NewFilesView NewFiles, IReadOnlyList<DailyNewFilesView> ByDay)> NewFilesAsync(IQueryable<SearchableFile> files, CancellationToken cancellationToken)
    {
        var zone = time.LocalTimeZone;
        var today = DateOnly.FromDateTime(time.GetLocalNow().Date);
        var monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
        var month = new DateOnly(today.Year, today.Month, 1);
        var firstDay = today.AddDays(1 - Days);
        // A day early, so no time zone change can leave a file out; the local day decides.
        var earliest = new DateTimeOffset((month < firstDay ? month : firstDay).AddDays(-1).ToDateTime(TimeOnly.MinValue), TimeSpan.Zero);
        var counts = new Dictionary<DateOnly, long>();
        await foreach (var seen in files.Where(file => file.FirstSeenUtc >= earliest).Select(file => file.FirstSeenUtc).AsAsyncEnumerable().WithCancellation(cancellationToken))
        {
            var day = DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(seen, zone).DateTime);
            // A clock that ran ahead still counts as today.
            if (day > today) day = today;
            counts[day] = counts.GetValueOrDefault(day) + 1;
        }

        long Since(DateOnly start) => counts.Where(day => day.Key >= start).Sum(day => day.Value);

        return (new NewFilesView(Since(today), Since(monday), Since(month)), [.. Enumerable.Range(0, Days).Select(firstDay.AddDays).Select(day => new DailyNewFilesView(day, counts.GetValueOrDefault(day)))]);
    }

    private static async Task<IReadOnlyList<SizeBandView>> SizeBandsAsync(IQueryable<SearchableFile> files, CancellationToken cancellationToken)
    {
        List<SizeBandView> bands = [];
        long? ceiling = null;
        foreach (var floor in BandFloors)
        {
            var below = ceiling ?? long.MaxValue;
            var band = files.Where(file => file.Size >= floor && file.Size < below);
            bands.Add(new SizeBandView(floor, ceiling, await band.LongCountAsync(cancellationToken), await band.SumAsync(file => file.Size, cancellationToken)));
            ceiling = floor;
        }

        return bands;
    }

    private static async Task<IReadOnlyList<CategoryCountView>> CategoriesAsync(PhotoIndexDbContext context, IQueryable<SearchableFile> files, CancellationToken cancellationToken)
    {
        // Working out each file's distinct categories before joining the files is five times faster than counting distinct files per category.
        var tagged = (from tag in context.FileTags
                      join term in context.Terms on tag.TermId equals term.Id
                      where term.Status == TermStatus.Active
                      select new { tag.ItemId, term.CategoryId }).Distinct();
        var counts = await (from row in tagged
                            join file in files on row.ItemId equals file.ItemId
                            group row by row.CategoryId into category
                            select new { category.Key, Count = category.LongCount() }).ToListAsync(cancellationToken);
        var names = await context.Categories.AsNoTracking().ToDictionaryAsync(category => category.Id, category => category.Name, cancellationToken);

        return [.. counts.Select(row => new CategoryCountView(names[row.Key], row.Count)).OrderByDescending(category => category.FileCount).ThenBy(category => category.Name, StringComparer.OrdinalIgnoreCase)];
    }
}
