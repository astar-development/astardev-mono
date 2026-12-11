using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>
/// Reads the matching files once, in a single pass, and counts them in .NET: with a million files one streamed read is several times faster than an aggregate query per statistic.
/// Only the category counts, which need the links, are left to SQL.
/// </summary>
internal sealed class FileStatisticsStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IFileStatisticsStore
{
    public async Task<Result<FileStatistics, StoreError>> ReadAsync(FileStatisticsCriteria criteria, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(token => ReadStatisticsAsync(criteria, token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    private async Task<FileStatistics> ReadStatisticsAsync(FileStatisticsCriteria criteria, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var tally = new FileTally(criteria);
        await foreach (var file in Files(context, criteria.Account).AsAsyncEnumerable().WithCancellation(cancellationToken).ConfigureAwait(false))
            tally.Add(file.ItemId, file.Name, file.Size, file.CreatedUtc, file.Uncategorised);

        return new FileStatistics(tally.FileCount, tally.TotalBytes, tally.NewToday, tally.NewThisWeek, tally.NewThisMonth, tally.SizeBands(),
            await LargestAsync(context, tally.Largest(), cancellationToken).ConfigureAwait(false),
            tally.Extensions(),
            await CategoriesAsync(context, criteria, cancellationToken).ConfigureAwait(false),
            tally.Uncategorised)
        { NewPerDay = tally.NewPerDay() };
    }

    // Walking each job's items through their index and looking each file up by key is several times faster than walking the files by size, so the size filter is left to the tally.
    private static IQueryable<ScopedFile> Files(CloudSyncDbContext context, Option<AccountId> account)
    {
        var files = from job in context.SyncJobs.AsNoTracking()
                    join item in context.Items on job.Id equals item.SyncJobId
                    join file in context.FileSearch on item.Id equals file.ItemId
                    select new { job.AccountId, File = new ScopedFile(file.ItemId, file.Name, file.Size, item.CreatedUtc, file.Uncategorised) };
        if (account is Option<AccountId>.Some chosen)
        {
            var accountId = chosen.Value;
            files = files.Where(row => row.AccountId == accountId);
        }

        return files.Select(row => row.File);
    }

    private static async Task<IReadOnlyList<LargeFile>> LargestAsync(CloudSyncDbContext context, IReadOnlyList<(ItemId ItemId, long Size)> largest, CancellationToken cancellationToken)
    {
        if (largest.Count == 0) return [];

        var ids = largest.Select(file => file.ItemId).ToList();
        var rows = await (from item in context.Items.AsNoTracking()
                          where ids.Contains(item.Id)
                          join job in context.SyncJobs on item.SyncJobId equals job.Id
                          join account in context.Accounts on job.AccountId equals account.Id
                          select new { item.Id, item.LocalPath, account.DisplayName }).ToDictionaryAsync(row => row.Id, cancellationToken).ConfigureAwait(false);

        return [.. largest.Where(file => rows.ContainsKey(file.ItemId)).Select(file => new LargeFile(file.ItemId, rows[file.ItemId].LocalPath, file.Size, rows[file.ItemId].DisplayName))];
    }

    private static async Task<IReadOnlyList<CategoryCount>> CategoriesAsync(CloudSyncDbContext context, FileStatisticsCriteria criteria, CancellationToken cancellationToken)
    {
        var files = from file in context.FileSearch
                    where file.Size >= 0
                    join item in context.Items on file.ItemId equals item.Id
                    join job in context.SyncJobs on item.SyncJobId equals job.Id
                    select new { file.ItemId, file.Name, job.AccountId };
        if (criteria.Account is Option<AccountId>.Some chosen)
        {
            var accountId = chosen.Value;
            files = files.Where(file => file.AccountId == accountId);
        }

        if (criteria.Extensions.Count > 0)
        {
            var patterns = criteria.Extensions.Select(extension => "%." + extension).ToList();
            files = files.Where(file => patterns.Any(pattern => EF.Functions.Like(file.Name, pattern)));
        }

        var rows = await (from link in context.FileLinks.AsNoTracking()
                          join term in context.Terms on link.TermId equals term.Id
                          where term.Status == TermStatus.Active
                          join category in context.Categories on term.CategoryId equals category.Id
                          join file in files on link.ItemId equals file.ItemId
                          group link.ItemId by category.Name into named
                          select new { Name = named.Key, Count = named.Distinct().LongCount() }).ToListAsync(cancellationToken).ConfigureAwait(false);

        return [.. rows.OrderByDescending(row => row.Count).ThenBy(row => row.Name, StringComparer.OrdinalIgnoreCase).Select(row => new CategoryCount(row.Name, row.Count))];
    }

    private sealed record ScopedFile(ItemId ItemId, string Name, long Size, DateTimeOffset CreatedUtc, bool Uncategorised);
}
