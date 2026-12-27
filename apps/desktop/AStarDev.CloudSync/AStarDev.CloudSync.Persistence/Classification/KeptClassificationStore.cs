using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>
/// Reads the kept tables in SQL. They are not in the EF model, because the user may delete them and an early form of the <c>DropClassification</c> migration did, and the model must fit every database.
/// </summary>
internal sealed class KeptClassificationStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IKeptClassificationStore
{
    // CROSS JOIN keeps SQLite on the FileLinks primary key, so a page never sorts. Files stored nowhere have a negative size.
    private const string UserTagsSql = """
        FROM FileLinks AS l CROSS JOIN FileSearch AS f ON f.ItemId = l.ItemId
        WHERE l.Origin = 'User' AND f.Size >= 0
        """;

    /// <inheritdoc/>
    public Task<Result<Option<KeptTermsPage>, StoreError>> ListTermsAsync(int skip, int take, CancellationToken cancellationToken)
        => ReadAsync(async (context, token) =>
        {
            var categories = await context.Database.SqlQueryRaw<KeptCategory>("SELECT Id, Name FROM Categories ORDER BY Name").ToListAsync(token).ConfigureAwait(false);
            var terms = await context.Database.SqlQueryRaw<KeptTerm>("SELECT Id, Text, CategoryId, Source, Status = 'Ignored' AS Ignored FROM Terms ORDER BY Id LIMIT {0} OFFSET {1}", take, skip).ToListAsync(token).ConfigureAwait(false);

            return new KeptTermsPage(categories, terms, await context.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM Terms").SingleAsync(token).ConfigureAwait(false));
        }, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<Option<KeptTagsPage>, StoreError>> ListUserTagsAsync(Option<KeptTag> after, int take, CancellationToken cancellationToken)
        => ReadAsync(async (context, token) =>
        {
            // Ids are stored as upper-case text, so empty strings sort before every tag.
            var (item, term) = after is Option<KeptTag>.Some last ? (BulkSql.Text(last.Value.ItemId.Value), BulkSql.Text(last.Value.TermId)) : (string.Empty, string.Empty);
            var total = after is Option<KeptTag>.Some ? Option.None<long>() : Option.Some(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS Value " + UserTagsSql).SingleAsync(token).ConfigureAwait(false));
            var rows = await context.Database.SqlQueryRaw<TagRow>("SELECT l.ItemId, l.TermId " + UserTagsSql + " AND (l.ItemId, l.TermId) > ({0}, {1}) ORDER BY l.ItemId, l.TermId LIMIT {2}", item, term, take + 1)
                .ToListAsync(token).ConfigureAwait(false);

            return new KeptTagsPage([.. rows.Take(take).Select(row => new KeptTag(new ItemId(row.ItemId), row.TermId))], rows.Count > take, total);
        }, cancellationToken);

    private async Task<Result<Option<T>, StoreError>> ReadAsync<T>(Func<CloudSyncDbContext, CancellationToken, Task<T>> read, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(async token =>
        {
            await using var context = await contextFactory.CreateDbContextAsync(token).ConfigureAwait(false);

            return await HoldsAnyAsync(context, token).ConfigureAwait(false) ? Option.Some(await read(context, token).ConfigureAwait(false)) : Option.None<T>();
        }, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    // With only some of the tables gone the read fails, so a client that copies them waits instead of taking the rest for never there.
    private static async Task<bool> HoldsAnyAsync(CloudSyncDbContext context, CancellationToken cancellationToken)
    {
        var tables = await context.Database.SqlQueryRaw<int>("SELECT count(*) AS Value FROM sqlite_master WHERE type = 'table' AND name IN ('Categories', 'Terms', 'FileLinks')").SingleAsync(cancellationToken).ConfigureAwait(false);

        return tables is 1 or 2 || (tables == 3 && await context.Database.SqlQueryRaw<int>("SELECT EXISTS (SELECT 1 FROM Categories) AS Value").SingleAsync(cancellationToken).ConfigureAwait(false) == 1);
    }

    /// <summary>One tag as SQL returns it.</summary>
    private sealed class TagRow
    {
        public Guid ItemId { get; set; }

        public Guid TermId { get; set; }
    }
}
