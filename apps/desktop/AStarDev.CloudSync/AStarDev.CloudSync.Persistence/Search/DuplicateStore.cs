using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>
/// Groups local snapshots by size and hash in SQL. Pairs that occur once are dropped through the <c>Size, Hash</c> index before any item is joined, so the cost follows the duplicates rather than the whole table.
/// A copy is keyed by its absolute path, so one file reached through two jobs counts once.
/// </summary>
internal sealed class DuplicateStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IDuplicateStore
{
    private const string FullPath = "rtrim(j.LocalRootPath, '/') || '/' || i.LocalPath";
    private const string OnDiskLocalFile = "s.SnapshotSource = 'Local' AND s.Hash IS NOT NULL AND i.IsOnDisk AND i.ItemType = 'File'";

    public async Task<Result<DuplicateGroupsPage, StoreError>> ListGroupsAsync(DuplicateCriteria criteria, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(token => ReadGroupsAsync(criteria, token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    public async Task<Result<Page<DuplicateCopy>, StoreError>> ListCopiesAsync(DuplicateGroupKey key, int skip, int take, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await ReadCopiesAsync(context, key, skip, take, token).ConfigureAwait(false);
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    /// <summary>Every duplicate group, unordered. Internal so a test can check its query plan.</summary>
    internal static IQueryable<DuplicateGroupRow> Groups(CloudSyncDbContext context) => context.Database.SqlQueryRaw<DuplicateGroupRow>(GroupsSql);

    private const string GroupsSql = $"""
        SELECT f.AccountId, f.AccountName, f.Size, f.Hash, COUNT(*) AS Copies
        FROM (SELECT DISTINCT j.AccountId, a.DisplayName AS AccountName, s.Size, s.Hash, {FullPath} AS FullPath
              FROM (SELECT Size, Hash FROM ItemSnapshots
                    WHERE SnapshotSource = 'Local' AND Hash IS NOT NULL AND Size > 0
                    GROUP BY Size, Hash HAVING COUNT(*) > 1) AS c
              JOIN ItemSnapshots AS s ON s.Size = c.Size AND s.Hash = c.Hash
              JOIN Items AS i ON i.Id = s.ItemId
              JOIN SyncJobs AS j ON j.Id = i.SyncJobId
              JOIN Accounts AS a ON a.Id = j.AccountId
              WHERE {OnDiskLocalFile}) AS f
        GROUP BY f.AccountId, f.Size, f.Hash
        HAVING COUNT(*) > 1
        """;

    private const string UnhashedSql = $"""
        SELECT COUNT(DISTINCT {FullPath}) AS Value
        FROM ItemSnapshots AS s
        JOIN Items AS i ON i.Id = s.ItemId
        JOIN SyncJobs AS j ON j.Id = i.SyncJobId
        WHERE s.SnapshotSource = 'Local' AND s.Hash IS NULL AND s.Size > 0 AND i.IsOnDisk AND i.ItemType = 'File'
        """;

    private const string CopiesSql = $$"""
        SELECT MIN(i.Id) AS ItemId, i.LocalPath, j.LocalRootPath, {{FullPath}} AS FullPath
        FROM ItemSnapshots AS s
        JOIN Items AS i ON i.Id = s.ItemId
        JOIN SyncJobs AS j ON j.Id = i.SyncJobId
        WHERE s.Size = {0} AND s.Hash = {1} AND j.AccountId = {2} AND {{OnDiskLocalFile}}
        GROUP BY {{FullPath}}
        """;

    private async Task<DuplicateGroupsPage> ReadGroupsAsync(DuplicateCriteria criteria, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var totals = await Groups(context).GroupBy(_ => 1).Select(all => new { Count = all.Count(), Wasted = all.Sum(group => group.Size * (group.Copies - 1)) }).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var rows = await Groups(context).OrderByDescending(group => group.Size * (group.Copies - 1)).ThenByDescending(group => group.Size).ThenBy(group => group.Hash).ThenBy(group => group.AccountId)
            .Skip(criteria.Skip).Take(criteria.Take).ToListAsync(cancellationToken).ConfigureAwait(false);
        var unhashed = await context.Database.SqlQueryRaw<int>(UnhashedSql).SingleAsync(cancellationToken).ConfigureAwait(false);
        var groups = new List<DuplicateGroup>(rows.Count);
        foreach (var row in rows)
        {
            var key = new DuplicateGroupKey(new AccountId(row.AccountId), row.Size, row.Hash);
            groups.Add(new DuplicateGroup(key, row.AccountName, await ReadCopiesAsync(context, key, 0, criteria.CopyTake, cancellationToken).ConfigureAwait(false)));
        }

        return new DuplicateGroupsPage(totals?.Count ?? 0, totals?.Wasted ?? 0, unhashed, groups);
    }

    private static async Task<Page<DuplicateCopy>> ReadCopiesAsync(CloudSyncDbContext context, DuplicateGroupKey key, int skip, int take, CancellationToken cancellationToken)
    {
        var account = key.AccountId.Value.ToString().ToUpperInvariant();
        // SQLite takes the bare columns from the row that gives MIN, so each path keeps one consistent item.
        var copies = context.Database.SqlQueryRaw<DuplicateCopyRow>(CopiesSql, key.Size, key.Hash, account);
        var total = await copies.CountAsync(cancellationToken).ConfigureAwait(false);
        var rows = await copies.OrderBy(copy => copy.FullPath).Skip(skip).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        var terms = await FileSearchStore.ActiveTermsAsync(context, [.. rows.Select(row => new ItemId(row.ItemId))], cancellationToken).ConfigureAwait(false);

        return new Page<DuplicateCopy>(total, [.. rows.Select(row =>
        {
            var id = new ItemId(row.ItemId);
            var path = new RelativePath(row.LocalPath);

            return new DuplicateCopy(id, path, row.LocalRootPath, FileSearchStore.Categories(terms[id]), FileSearchStore.FirstTerm(path, terms[id].Select(term => term.Text)));
        })]);
    }

    /// <summary>One duplicate group as SQL returns it.</summary>
    internal sealed class DuplicateGroupRow
    {
        /// <summary>The account of the copies.</summary>
        public Guid AccountId { get; set; }

        /// <summary>The account's display name.</summary>
        public string AccountName { get; set; } = string.Empty;

        /// <summary>The size of each copy.</summary>
        public long Size { get; set; }

        /// <summary>The local hash of each copy.</summary>
        public string Hash { get; set; } = string.Empty;

        /// <summary>How many distinct absolute paths hold the content.</summary>
        public int Copies { get; set; }
    }

    private sealed class DuplicateCopyRow
    {
        public Guid ItemId { get; set; }

        public string LocalPath { get; set; } = string.Empty;

        public string LocalRootPath { get; set; } = string.Empty;

        public string FullPath { get; set; } = string.Empty;
    }
}
