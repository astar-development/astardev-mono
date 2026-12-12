using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoManager.Duplicates;

/// <summary>Where a set of exact duplicates sorts, and the content its copies share. Pass the last set's key to <see cref="ExactDuplicates.PageAsync"/> for the next page.</summary>
/// <param name="WastedBytes">The space the redundant copies take: (copies - 1) x size.</param>
/// <param name="Size">The size of each copy in bytes.</param>
/// <param name="LocalHash">The local QuickXorHash of each copy, in base64.</param>
internal sealed record ExactDuplicateSetKey(long WastedBytes, long Size, string LocalHash);

/// <summary>Photos with the same size and local hash at two or more absolute paths, across every account.</summary>
/// <param name="Key">The shared content and the wasted space.</param>
/// <param name="Photos">One photo per absolute path, ordered by that path.</param>
internal sealed record ExactDuplicateSet(ExactDuplicateSetKey Key, IReadOnlyList<Photo> Photos)
{
    /// <summary>How many copies the set holds: one per absolute path.</summary>
    public int Copies => Photos.Count;

    /// <summary>Whether the copies sit in more than one account; CloudSync treats such copies as intentional.</summary>
    public bool SpansAccounts => Photos.Select(photo => photo.AccountId).Distinct().Skip(1).Any();
}

/// <summary>The totals over every set of exact duplicates.</summary>
/// <param name="Sets">How many sets there are.</param>
/// <param name="RedundantCopies">How many copies could go, keeping one per set.</param>
/// <param name="WastedBytes">The space those copies take.</param>
/// <param name="NotHashed">How many photos on disk CloudSync has not hashed yet, so they are in no set.</param>
internal sealed record ExactDuplicateTotals(int Sets, long RedundantCopies, long WastedBytes, long NotHashed);

/// <summary>
/// Finds photos stored more than once, across every account, in the photo index: the same size and local QuickXorHash at two or more absolute paths.
/// One absolute path counts once, so a file reached through two sync jobs is one copy, as in CloudSync. Empty files and photos not on disk are left out.
/// Pairs that occur once are dropped through the <c>Size, LocalHash</c> index before any row is read, so the cost follows the duplicates rather than the whole table.
/// </summary>
/// <param name="database">The photo index database.</param>
internal sealed class ExactDuplicates(PhotoDatabase database)
{
    private const string SetsSql = """
        SELECT s.Size, s.LocalHash, s.Copies, s.WastedBytes
        FROM (SELECT p.Size, p.LocalHash, COUNT(DISTINCT p.LocalPath) AS Copies, (COUNT(DISTINCT p.LocalPath) - 1) * p.Size AS WastedBytes
              FROM (SELECT Size, LocalHash FROM Photos WHERE LocalHash IS NOT NULL AND Size > 0 GROUP BY Size, LocalHash HAVING COUNT(*) > 1) AS c
              JOIN Photos AS p ON p.Size = c.Size AND p.LocalHash = c.LocalHash
              WHERE p.LocalPath IS NOT NULL
              GROUP BY p.Size, p.LocalHash
              HAVING COUNT(DISTINCT p.LocalPath) > 1) AS s
        WHERE s.WastedBytes < {0} OR (s.WastedBytes = {0} AND (s.Size < {1} OR (s.Size = {1} AND s.LocalHash > {2})))
        """;

    private const string NotHashedSql = "SELECT COUNT(DISTINCT LocalPath) AS Value FROM Photos WHERE LocalPath IS NOT NULL AND LocalHash IS NULL AND Size > 0";

    // The set keys travel as one JSON array of [size, hash] pairs, so a page of any size fits one parameter. MIN keeps one photo per absolute path.
    private const string PhotosSql = """
        SELECT * FROM Photos WHERE ItemId IN (
            SELECT MIN(p.ItemId)
            FROM json_each({0}) AS k
            JOIN Photos AS p ON p.Size = json_extract(k.value, '$[0]') AND p.LocalHash = json_extract(k.value, '$[1]')
            WHERE p.LocalPath IS NOT NULL
            GROUP BY p.Size, p.LocalHash, p.LocalPath)
        """;

    private bool migrated;

    /// <summary>The totals over every set, and how many photos are not hashed yet.</summary>
    /// <returns>The totals; or why the photo index could not be read.</returns>
    public Task<Result<ExactDuplicateTotals, string>> TotalsAsync(CancellationToken cancellationToken)
        => ReadAsync(async (context, token) =>
        {
            var totals = await Sets(context, null).GroupBy(_ => 1)
                .Select(all => new { Sets = all.Count(), Redundant = all.Sum(set => (long)set.Copies - 1), Wasted = all.Sum(set => set.WastedBytes) })
                .SingleOrDefaultAsync(token);
            var notHashed = await context.Database.SqlQueryRaw<long>(NotHashedSql).SingleAsync(token);

            return new ExactDuplicateTotals(totals?.Sets ?? 0, totals?.Redundant ?? 0, totals?.Wasted ?? 0, notHashed);
        }, cancellationToken);

    /// <summary>One page of sets, most wasted space first, then the larger size, then the hash.</summary>
    /// <param name="after">The last set of the previous page; <see langword="null"/> for the first page.</param>
    /// <param name="take">The most sets to return.</param>
    /// <returns>The sets with their photos, fewer than <paramref name="take"/> on the last page; or why the photo index could not be read.</returns>
    public Task<Result<IReadOnlyList<ExactDuplicateSet>, string>> PageAsync(ExactDuplicateSetKey? after, int take, CancellationToken cancellationToken)
        => ReadAsync<IReadOnlyList<ExactDuplicateSet>>(async (context, token) =>
        {
            var keys = await Sets(context, after).OrderByDescending(set => set.WastedBytes).ThenByDescending(set => set.Size).ThenBy(set => set.LocalHash)
                .Take(take).Select(set => new ExactDuplicateSetKey(set.WastedBytes, set.Size, set.LocalHash)).ToListAsync(token);
            if (keys.Count == 0) return [];

            var pairs = JsonSerializer.Serialize(keys.Select(key => new object[] { key.Size, key.LocalHash }));
            var photos = (await context.Photos.FromSqlRaw(PhotosSql, pairs).AsNoTracking().ToListAsync(token)).ToLookup(photo => (photo.Size, photo.LocalHash!));

            return [.. keys.Select(key => new ExactDuplicateSet(key, [.. photos[(key.Size, key.LocalHash)].OrderBy(photo => photo.LocalPath, StringComparer.Ordinal)]))];
        }, cancellationToken);

    /// <summary>Every set after <paramref name="after"/>, unordered. Internal so a test can check its query plan.</summary>
    internal static IQueryable<ExactDuplicateSetRow> Sets(PhotoIndexDbContext context, ExactDuplicateSetKey? after)
        => context.Database.SqlQueryRaw<ExactDuplicateSetRow>(SetsSql, after?.WastedBytes ?? long.MaxValue, after?.Size ?? long.MaxValue, after?.LocalHash ?? string.Empty);

    private async Task<Result<T, string>> ReadAsync<T>(Func<PhotoIndexDbContext, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        if (!migrated && await database.MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return notMigrated.Error;

        migrated = true;

        return await Try.RunAsync(async token =>
        {
            await using var context = database.CreateContext();

            return await read(context, token);
        }, cancellationToken).ToResultAsync(exception => exception.Message);
    }

    /// <summary>One set of exact duplicates as SQL returns it.</summary>
    internal sealed class ExactDuplicateSetRow
    {
        /// <summary>The size of each copy.</summary>
        public long Size { get; set; }

        /// <summary>The local hash of each copy.</summary>
        public string LocalHash { get; set; } = string.Empty;

        /// <summary>How many distinct absolute paths hold the content.</summary>
        public int Copies { get; set; }

        /// <summary>(copies - 1) x size.</summary>
        public long WastedBytes { get; set; }
    }
}
