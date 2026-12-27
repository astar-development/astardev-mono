using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>
/// Pages files and removed items together by item id, never by offset, so every page costs the same however deep it is.
/// Each side reads at most one page more than asked through its primary key, and the two are merged and cut in SQL.
/// A changed file that is now stored nowhere is answered as removed, so a client following changes drops it.
/// Change numbers come from the one-row <c>ChangeCounter</c> table, bumped by triggers inside each write. SQLite has one writer, so a number taken by a write still open is above the committed value a reader sees,
/// and a cursor read before a page never skips a change committed later.
/// </summary>
internal sealed class ImageFileStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IImageFileStore
{
    // Ids are stored as upper-case text, so the empty string sorts before every id.
    private const string PageSql = """
        SELECT * FROM (
            SELECT * FROM (
                SELECT f.ItemId, f.Size, j.AccountId, a.DisplayName AS AccountName, i.LocalPath, j.LocalRootPath, i.IsOnDisk,
                       CASE WHEN i.IsOnDisk THEN l.Hash END AS LocalHash,
                       CASE WHEN i.IsOnDisk THEN l.ModifiedUtc ELSE coalesce(r.ModifiedUtc, l.ModifiedUtc, i.UpdatedUtc) END AS ModifiedTicks,
                       i.CreatedUtc AS FirstSeenTicks
                FROM FileSearch AS f
                JOIN Items AS i ON i.Id = f.ItemId
                JOIN SyncJobs AS j ON j.Id = i.SyncJobId
                JOIN Accounts AS a ON a.Id = j.AccountId
                LEFT JOIN ItemSnapshots AS l ON l.ItemId = i.Id AND l.SnapshotSource = 'Local'
                LEFT JOIN ItemSnapshots AS r ON r.ItemId = i.Id AND r.SnapshotSource = 'Remote'
                WHERE f.ItemId > {0} AND f.Size >= {1} AND i.ChangeNumber > {2}
                  AND EXISTS (SELECT 1 FROM json_each({3}) WHERE f.Name LIKE '%.' || value) <> {6}
                ORDER BY f.ItemId LIMIT {4})
            UNION ALL
            SELECT * FROM (
                SELECT ItemId, -1, NULL, NULL, NULL, NULL, 0, NULL, 0, 0
                FROM RemovedItems AS d
                WHERE d.ItemId > {0} AND d.ChangeNumber > {5} AND NOT EXISTS (SELECT 1 FROM Items WHERE Id = d.ItemId)
                ORDER BY d.ItemId LIMIT {4}))
        ORDER BY ItemId LIMIT {4}
        """;

    public async Task<Result<ImageFileListing, StoreError>> ListAsync(ImageFileCriteria criteria, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(token => ReadAsync(criteria, token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    private const string CounterSql = "SELECT Value, PruneFloor FROM ChangeCounter WHERE Id = 1";

    // The floor rises to the highest change number forgotten, so a cursor below it may have missed a removal.
    private const string PruneSql = """
        UPDATE ChangeCounter SET PruneFloor = max(PruneFloor, coalesce((SELECT max(ChangeNumber) FROM RemovedItems WHERE RemovedUtc < {0}), 0)) WHERE Id = 1;
        DELETE FROM RemovedItems WHERE RemovedUtc < {0};
        """;

    /// <summary>Forgets the removed items deleted before <paramref name="cutoff"/>, raising the lowest cursor still answered without a full resync.</summary>
    /// <param name="cutoff">Removed items deleted before this instant are forgotten.</param>
    /// <param name="cancellationToken">Cancelling abandons the prune.</param>
    /// <returns>How many removed items were forgotten, or <see cref="StorageFailed"/>.</returns>
    public async Task<Result<int, StoreError>> PruneRemovedAsync(DateTimeOffset cutoff, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);
            context.WritesNoPlanInput = true;
            await using var transaction = await context.Database.BeginTransactionAsync(token).ConfigureAwait(false);
            var forgotten = await context.RemovedItems.CountAsync(row => row.RemovedUtc < cutoff, token).ConfigureAwait(false);
            await context.Database.ExecuteSqlRawAsync(PruneSql, [UtcTicksConverter.ToStored(cutoff)], token).ConfigureAwait(false);
            await transaction.CommitAsync(token).ConfigureAwait(false);

            return forgotten;
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    private async Task<ImageFileListing> ReadAsync(ImageFileCriteria criteria, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        // Read before the page, so a change committed while the page is read is listed again rather than missed.
        var counter = await context.Database.SqlQueryRaw<CounterRow>(CounterSql).SingleAsync(cancellationToken).ConfigureAwait(false);
        var since = criteria.SinceChange is Option<long>.Some some ? some.Value : (long?)null;
        if (since is { } cursor && (cursor < counter.PruneFloor || cursor > counter.Value)) return new ImageFileListing([], false, counter.Value, true);

        var after = criteria.After is Option<ItemId>.Some first ? first.Value.Value.ToString().ToUpperInvariant() : string.Empty;
        var (smallest, changedAfter, removedAfter) = since is { } from ? (long.MinValue, from, from) : (0L, -1L, long.MaxValue);
        var extensions = JsonSerializer.Serialize(criteria.Extensions);

        var rows = await context.Database.SqlQueryRaw<PageRow>(PageSql, after, smallest, changedAfter, extensions, criteria.Take + 1, removedAfter, criteria.AllExcept).ToListAsync(cancellationToken).ConfigureAwait(false);
        var page = rows.Take(criteria.Take).ToList();
        var ids = page.Where(row => row.Size >= 0).Select(row => new ItemId(row.ItemId)).ToList();
        var terms = (await (from link in context.FileLinks.AsNoTracking()
                            where ids.Contains(link.ItemId)
                            join term in context.Terms on link.TermId equals term.Id
                            join category in context.Categories on term.CategoryId equals category.Id
                            where term.Status == TermStatus.Active
                            select new LinkedTerm(link.ItemId, link.TermId, term.Text, category.Name)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(row => row.ItemId);

        return new ImageFileListing([.. page.Select(row => Entry(row, terms))], rows.Count > criteria.Take, counter.Value, false);
    }

    private static ImageFileEntry Entry(PageRow row, ILookup<ItemId, LinkedTerm> terms)
    {
        var id = new ItemId(row.ItemId);
        if (row.Size < 0) return new ImageFileEntry(id, Option.None<ListedImageFile>());

        var linked = terms[id].ToList();

        return new ImageFileEntry(id, Option.Some(new ListedImageFile(new AccountId(row.AccountId!.Value), row.AccountName!, new RelativePath(row.LocalPath!), row.LocalRootPath!, row.IsOnDisk, row.Size, Option.FromNullable(row.LocalHash),
            new DateTimeOffset(row.ModifiedTicks, TimeSpan.Zero), new DateTimeOffset(row.FirstSeenTicks, TimeSpan.Zero), [.. linked.Select(term => term.TermId)])
        {
            Categories = [.. linked.Select(term => term.Category).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)],
            Places = [.. linked.Where(term => string.Equals(term.Category, PlaceCategory, StringComparison.OrdinalIgnoreCase)).Select(term => term.Text).Order(StringComparer.Ordinal)]
        }));
    }

    // The category the shipped place seed (GeoNames) fills; the photo manager shows these terms as place names.
    private const string PlaceCategory = "Place";

    /// <summary>One active term linked to a listed file, with its text and its category's name.</summary>
    private sealed record LinkedTerm(ItemId ItemId, TermId TermId, string Text, string Category);

    /// <summary>The change counter as SQL returns it.</summary>
    private sealed class CounterRow
    {
        public long Value { get; set; }

        public long PruneFloor { get; set; }
    }

    /// <summary>One file or removed item as SQL returns it; a removed item has a negative size and no file values.</summary>
    private sealed class PageRow
    {
        public Guid ItemId { get; set; }

        public long Size { get; set; }

        public Guid? AccountId { get; set; }

        public string? AccountName { get; set; }

        public string? LocalPath { get; set; }

        public string? LocalRootPath { get; set; }

        public bool IsOnDisk { get; set; }

        public string? LocalHash { get; set; }

        public long ModifiedTicks { get; set; }

        public long FirstSeenTicks { get; set; }
    }
}
