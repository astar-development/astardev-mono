using System.Runtime.CompilerServices;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

/// <summary>SQLite implementation of <see cref="IFileClassificationStore"/>. Each call uses its own short-lived context, so calls may overlap.</summary>
internal sealed class FileClassificationStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IFileClassificationStore
{
    private const int BatchSize = 1000;
    private const int StatementRows = 1000;

    // CROSS JOIN keeps SQLite on the FileLinks primary key, so a page never sorts. Files stored nowhere have a negative size.
    private const string UserLinksSql = """
        FROM FileLinks AS l CROSS JOIN FileSearch AS f ON f.ItemId = l.ItemId
        WHERE l.Origin = 'User' AND f.Size >= 0
        """;

    /// <inheritdoc/>
    public async Task<Result<Unit, ClassificationError>> ReplaceAutoLinksAsync(IReadOnlyList<ItemTermLinks> updates, CancellationToken cancellationToken)
    {
        foreach (var batch in updates.Chunk(BatchSize))
        {
            var result = await ClassificationStore.RunAsync<Unit>(contextFactory, (context, token) => ReplaceBatchAsync(context, batch, token), null, cancellationToken).ConfigureAwait(false);
            if (result is Fail<Unit, ClassificationError>) return result;
        }

        return new Ok<Unit, ClassificationError>(Unit.Instance);
    }

    /// <inheritdoc/>
    public async Task<Result<Unit, ClassificationError>> ReplaceAutoLinksAsync(SyncJobId syncJobId, IReadOnlyList<RemoteItemTermLinks> updates, CancellationToken cancellationToken)
    {
        foreach (var batch in updates.Chunk(BatchSize))
        {
            var result = await ClassificationStore.RunAsync<Unit>(contextFactory, (context, token) => ReplaceRemoteBatchAsync(context, syncJobId, batch, token), null, cancellationToken).ConfigureAwait(false);
            if (result is Fail<Unit, ClassificationError>) return result;
        }

        return new Ok<Unit, ClassificationError>(Unit.Instance);
    }

    /// <inheritdoc/>
    public Task<Result<Unit, ClassificationError>> AssignUserLinkAsync(ItemId itemId, TermId termId, CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<Unit>(contextFactory, async (context, token) =>
        {
            if (!await context.Items.AnyAsync(item => item.Id == itemId, token).ConfigureAwait(false)) return new Fail<Unit, ClassificationError>(new ItemNotFound(itemId));
            if (!await context.Terms.AnyAsync(term => term.Id == termId, token).ConfigureAwait(false)) return new Fail<Unit, ClassificationError>(new TermNotFound(termId));

            var link = await context.FileLinks.SingleOrDefaultAsync(row => row.ItemId == itemId && row.TermId == termId, token).ConfigureAwait(false);
            if (link is null) context.FileLinks.Add(new FileLinkEntity { ItemId = itemId, TermId = termId, Origin = FileLinkOrigin.User });
            else link.Origin = FileLinkOrigin.User;

            await context.SaveChangesAsync(token).ConfigureAwait(false);

            return new Ok<Unit, ClassificationError>(Unit.Instance);
        }, null, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<bool, ClassificationError>> RemoveLinkAsync(ItemId itemId, TermId termId, CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<bool>(contextFactory, async (context, token) =>
            new Ok<bool, ClassificationError>(await context.FileLinks.Where(row => row.ItemId == itemId && row.TermId == termId).ExecuteDeleteAsync(token).ConfigureAwait(false) > 0), null, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<TermId>, ClassificationError>> GetTermsForItemAsync(ItemId itemId, CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<IReadOnlyList<TermId>>(contextFactory, async (context, token) =>
            new Ok<IReadOnlyList<TermId>, ClassificationError>(await context.FileLinks.AsNoTracking().Where(link => link.ItemId == itemId).Select(link => link.TermId).ToListAsync(token).ConfigureAwait(false)), null, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyList<ItemId>, ClassificationError>> GetItemsForTermAsync(TermId termId, CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<IReadOnlyList<ItemId>>(contextFactory, async (context, token) =>
            new Ok<IReadOnlyList<ItemId>, ClassificationError>(await context.FileLinks.AsNoTracking().Where(link => link.TermId == termId).Select(link => link.ItemId).ToListAsync(token).ConfigureAwait(false)), null, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<TermFilesPage, ClassificationError>> GetFilesForTermAsync(TermId termId, int skip, int take, CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<TermFilesPage>(contextFactory, async (context, token) =>
        {
            var files = from link in context.FileLinks.AsNoTracking()
                        where link.TermId == termId
                        join item in context.Items on link.ItemId equals item.Id
                        join job in context.SyncJobs on item.SyncJobId equals job.Id
                        join account in context.Accounts on job.AccountId equals account.Id
                        select new { item.Id, item.LocalPath, account.DisplayName };
            var total = await files.CountAsync(token).ConfigureAwait(false);
            var page = await files.OrderBy(file => file.LocalPath).ThenBy(file => file.Id).Skip(skip).Take(take).ToListAsync(token).ConfigureAwait(false);

            return new Ok<TermFilesPage, ClassificationError>(new TermFilesPage(total, [.. page.Select(file => new TermFile(file.Id, file.LocalPath, file.DisplayName))]));
        }, null, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<UserFileLinksPage, ClassificationError>> ListUserLinksAsync(Option<UserFileLink> after, int take, CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<UserFileLinksPage>(contextFactory, async (context, token) =>
        {
            // Ids are stored as upper-case text, so empty strings sort before every link.
            var (item, term) = after is Option<UserFileLink>.Some some ? (BulkSql.Text(some.Value.ItemId.Value), BulkSql.Text(some.Value.TermId.Value)) : (string.Empty, string.Empty);
            var total = after is Option<UserFileLink>.Some ? Option.None<long>() : Option.Some(await context.Database.SqlQueryRaw<long>("SELECT count(*) AS Value " + UserLinksSql).SingleAsync(token).ConfigureAwait(false));
            var rows = await context.Database.SqlQueryRaw<UserLinkRow>("SELECT l.ItemId, l.TermId " + UserLinksSql + " AND (l.ItemId, l.TermId) > ({0}, {1}) ORDER BY l.ItemId, l.TermId LIMIT {2}", item, term, take + 1)
                .ToListAsync(token).ConfigureAwait(false);

            return new Ok<UserFileLinksPage, ClassificationError>(new UserFileLinksPage([.. rows.Take(take).Select(row => new UserFileLink(new ItemId(row.ItemId), new TermId(row.TermId)))], rows.Count > take, total));
        }, null, cancellationToken);

    /// <inheritdoc/>
    public Task<Result<IReadOnlyDictionary<TermId, int>, ClassificationError>> GetFileCountsAsync(CancellationToken cancellationToken)
        => ClassificationStore.RunAsync<IReadOnlyDictionary<TermId, int>>(contextFactory, async (context, token) =>
        {
            var counts = await context.FileLinks.AsNoTracking().GroupBy(link => link.TermId).Select(group => new { TermId = group.Key, Count = group.Count() }).ToListAsync(token).ConfigureAwait(false);

            return new Ok<IReadOnlyDictionary<TermId, int>, ClassificationError>(counts.ToDictionary(row => row.TermId, row => row.Count));
        }, null, cancellationToken);

    private static async Task<Result<Unit, ClassificationError>> ReplaceRemoteBatchAsync(CloudSyncDbContext context, SyncJobId syncJobId, RemoteItemTermLinks[] batch, CancellationToken cancellationToken)
    {
        var remoteIds = batch.Select(update => update.RemoteItemId).Distinct().ToList();
        var resolved = (await context.Items.AsNoTracking().Where(item => item.SyncJobId == syncJobId && remoteIds.Contains(item.RemoteItemId)).Select(item => new { item.RemoteItemId, item.Id }).ToListAsync(cancellationToken).ConfigureAwait(false))
            .GroupBy(item => item.RemoteItemId)
            .ToDictionary(group => group.Key, group => group.First().Id);

        return await ReplaceBatchAsync(context, [.. batch.Where(update => resolved.ContainsKey(update.RemoteItemId)).Select(update => new ItemTermLinks(resolved[update.RemoteItemId], update.TermIds))], cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Result<Unit, ClassificationError>> ReplaceBatchAsync(CloudSyncDbContext context, ItemTermLinks[] batch, CancellationToken cancellationToken)
    {
        var (remove, add) = await FindLinkChangesAsync(context, batch, cancellationToken).ConfigureAwait(false);
        await SaveLinkChangesAsync(context, remove, add, cancellationToken).ConfigureAwait(false);

        return new Ok<Unit, ClassificationError>(Unit.Instance);
    }

    private static async Task<(List<(ItemId ItemId, TermId TermId)> Remove, List<(ItemId ItemId, TermId TermId)> Add)> FindLinkChangesAsync(CloudSyncDbContext context, ItemTermLinks[] batch, CancellationToken cancellationToken)
    {
        var itemIds = batch.Select(update => update.ItemId).Distinct().ToList();
        var stored = (await context.Items.AsNoTracking().Where(item => itemIds.Contains(item.Id)).Select(item => item.Id).ToListAsync(cancellationToken).ConfigureAwait(false)).ToHashSet();
        var existing = (await context.FileLinks.AsNoTracking().Where(link => itemIds.Contains(link.ItemId)).ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(link => link.ItemId);
        List<(ItemId ItemId, TermId TermId)> remove = [];
        List<(ItemId ItemId, TermId TermId)> add = [];
        foreach (var update in batch.Where(update => stored.Contains(update.ItemId)))
        {
            var current = existing[update.ItemId].ToList();
            var wanted = update.TermIds.ToHashSet();
            var held = current.Select(link => link.TermId).ToHashSet();
            remove.AddRange(current.Where(link => link.Origin == FileLinkOrigin.Auto && !wanted.Contains(link.TermId)).Select(link => (link.ItemId, link.TermId)));
            add.AddRange(wanted.Where(termId => !held.Contains(termId)).Select(termId => (update.ItemId, termId)));
        }

        return (remove, add);
    }

    private static async Task SaveLinkChangesAsync(CloudSyncDbContext context, List<(ItemId ItemId, TermId TermId)> remove, List<(ItemId ItemId, TermId TermId)> add, CancellationToken cancellationToken)
    {
        if (remove.Count == 0 && add.Count == 0) return;

        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        foreach (var rows in remove.Chunk(StatementRows))
            await context.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                "DELETE FROM FileLinks WHERE Origin = 'Auto' AND (ItemId, TermId) IN (VALUES " + BulkSql.Rows(rows.Length, 2) + ")",
                [.. rows.SelectMany(row => new object[] { BulkSql.Text(row.ItemId.Value), BulkSql.Text(row.TermId.Value) })]), cancellationToken).ConfigureAwait(false);

        foreach (var rows in add.Chunk(StatementRows))
            await context.Database.ExecuteSqlAsync(FormattableStringFactory.Create(
                "INSERT OR IGNORE INTO FileLinks (ItemId, TermId, Origin) VALUES " + BulkSql.Rows(rows.Length, 3),
                [.. rows.SelectMany(row => new object[] { BulkSql.Text(row.ItemId.Value), BulkSql.Text(row.TermId.Value), nameof(FileLinkOrigin.Auto) })]), cancellationToken).ConfigureAwait(false);

        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>One user link as SQL returns it.</summary>
    private sealed class UserLinkRow
    {
        public Guid ItemId { get; set; }

        public Guid TermId { get; set; }
    }
}
