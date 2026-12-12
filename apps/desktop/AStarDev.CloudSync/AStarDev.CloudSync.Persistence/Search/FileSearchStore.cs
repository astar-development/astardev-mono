using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.CloudSync.Persistence;

internal sealed class FileSearchStore(IDbContextFactory<CloudSyncDbContext> contextFactory) : IFileSearchStore
{
    private const string NameMatches = "name_matches";

    public async Task<Result<FileSearchPage, StoreError>> SearchAsync(FileSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(token => ReadAsync(criteria, token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    public async Task<Result<IReadOnlyDictionary<TermId, int>, StoreError>> CountFilesByTermAsync(CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(CountAsync, cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(StoreError (exception) => new StorageFailed(exception.Message));
    }

    private async Task<IReadOnlyDictionary<TermId, int>> CountAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var counts = await (from link in context.FileLinks.AsNoTracking()
                            join file in context.FileSearch on link.ItemId equals file.ItemId
                            where file.Size >= 0
                            group link by link.TermId into term
                            select new { TermId = term.Key, Count = term.Count() }).ToListAsync(cancellationToken).ConfigureAwait(false);

        return counts.ToDictionary(row => row.TermId, row => row.Count);
    }

    private async Task<FileSearchPage> ReadAsync(FileSearchCriteria criteria, CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        var filtered = await WithTermIdsAsync(context, Filter(context, criteria), criteria.TermIds, cancellationToken).ConfigureAwait(false);
        var matches = await WithTermAsync(context, filtered, criteria.Term, criteria.TermInsideWords, cancellationToken).ConfigureAwait(false);
        var total = await matches.CountAsync(cancellationToken).ConfigureAwait(false);
        var ids = await Order(matches, criteria).Skip(criteria.Skip).Take(criteria.Take).Select(file => file.ItemId).ToListAsync(cancellationToken).ConfigureAwait(false);

        return new FileSearchPage(total, await DescribeAsync(context, ids, cancellationToken).ConfigureAwait(false));
    }

    private static IQueryable<FileSearchEntity> Filter(CloudSyncDbContext context, FileSearchCriteria criteria)
    {
        var files = Named(context, criteria.Name, criteria.IncludeFolders).AsNoTracking().Where(file => file.Size >= 0);
        if (criteria.LargerThan is { } larger) files = files.Where(file => file.Size > larger);
        if (criteria.SmallerThan is { } smaller) files = files.Where(file => file.Size < smaller);
        if (criteria.Account is Option<AccountId>.Some account) files = files.Where(file => file.AccountId == account.Value);
        if (criteria.ModifiedFrom is Option<DateTimeOffset>.Some from) files = files.Where(file => file.ModifiedUtc >= from.Value);
        if (criteria.ModifiedBefore is Option<DateTimeOffset>.Some before) files = files.Where(file => file.ModifiedUtc < before.Value);
        if (criteria.Extensions.Count > 0)
        {
            var extensions = criteria.Extensions.Select(extension => extension.ToLowerInvariant()).ToList();
            files = files.Where(file => extensions.Contains(file.Extension));
        }

        return files;
    }

    // The chosen terms are few, so they are grouped by category in .NET: any active term of a group matches, and every group must match.
    private static async Task<IQueryable<FileSearchEntity>> WithTermIdsAsync(CloudSyncDbContext context, IQueryable<FileSearchEntity> files, IReadOnlyList<TermId> termIds, CancellationToken cancellationToken)
    {
        if (termIds.Count == 0) return files;

        var chosen = await context.Terms.AsNoTracking().Where(term => termIds.Contains(term.Id)).Select(term => new { term.Id, term.CategoryId, term.Status }).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (chosen.Count == 0) return files.Where(_ => false);

        foreach (var group in chosen.GroupBy(term => term.CategoryId))
            files = LinkedTo(context, files, [.. group.Where(term => term.Status == TermStatus.Active).Select(term => term.Id)]);

        return files;
    }

    // Reading the links by term and the files by id (an IN list) is ~20 times faster on a million files than testing each file's links in name order.
    private static IQueryable<FileSearchEntity> LinkedTo(CloudSyncDbContext context, IQueryable<FileSearchEntity> files, List<TermId> termIds)
        => files.Where(file => context.FileLinks.Where(link => termIds.Contains(link.TermId)).Select(link => link.ItemId).Contains(file.ItemId));

    // Terms are few next to files, so matching text in .NET keeps the folding the same as the name filter's.
    private static async Task<IQueryable<FileSearchEntity>> WithTermAsync(CloudSyncDbContext context, IQueryable<FileSearchEntity> files, string term, bool insideWords, CancellationToken cancellationToken)
    {
        var folded = TextMatch.Fold(term.Trim());
        if (folded.Length == 0) return files;

        var active = await context.Terms.AsNoTracking().Where(entry => entry.Status == TermStatus.Active).Select(entry => new { entry.Id, entry.Text }).ToListAsync(cancellationToken).ConfigureAwait(false);
        var ids = active.Where(entry => TextMatch.TermMatches(entry.Text, folded, insideWords)).Select(entry => entry.Id).ToList();

        return LinkedTo(context, files, ids);
    }

    // SQLite folds neither accents nor non-ASCII case, so the comparison is done by .NET, through a function that holds this search's words.
    private static IQueryable<FileSearchEntity> Named(CloudSyncDbContext context, string name, bool includeFolders)
    {
        var words = TextMatch.Words(name);
        if (words.Length == 0) return context.FileSearch;

        ((SqliteConnection)context.Database.GetDbConnection()).CreateFunction(NameMatches, (string value) => TextMatch.ContainsEveryWord(value, words), isDeterministic: true);

        return includeFolders ? context.FileSearch.FromSql($"SELECT * FROM FileSearch WHERE name_matches(Path)") : context.FileSearch.FromSql($"SELECT * FROM FileSearch WHERE name_matches(Name)");
    }

    private static IQueryable<FileSearchEntity> Order(IQueryable<FileSearchEntity> files, FileSearchCriteria criteria) => (criteria.Sort, criteria.Descending) switch
    {
        (FileSearchSort.Size, false) => files.OrderBy(file => file.Size).ThenBy(file => file.ItemId),
        (FileSearchSort.Size, true) => files.OrderByDescending(file => file.Size).ThenByDescending(file => file.ItemId),
        (FileSearchSort.Category, false) => files.OrderBy(file => file.Uncategorised).ThenBy(file => file.Category).ThenBy(file => file.Name).ThenBy(file => file.ItemId),
        (FileSearchSort.Category, true) => files.OrderBy(file => file.Uncategorised).ThenByDescending(file => file.Category).ThenByDescending(file => file.Name).ThenByDescending(file => file.ItemId),
        (_, false) => files.OrderBy(file => file.Name).ThenBy(file => file.ItemId),
        (_, true) => files.OrderByDescending(file => file.Name).ThenByDescending(file => file.ItemId)
    };

    private static async Task<IReadOnlyList<FoundFile>> DescribeAsync(CloudSyncDbContext context, List<ItemId> ids, CancellationToken cancellationToken)
    {
        if (ids.Count == 0) return [];

        var rows = await (from file in context.FileSearch.AsNoTracking()
                          where ids.Contains(file.ItemId)
                          join item in context.Items on file.ItemId equals item.Id
                          join job in context.SyncJobs on item.SyncJobId equals job.Id
                          join account in context.Accounts on job.AccountId equals account.Id
                          select new { file.ItemId, file.Size, item.LocalPath, item.IsOnDisk, job.LocalRootPath, account.DisplayName }).ToDictionaryAsync(row => row.ItemId, cancellationToken).ConfigureAwait(false);
        var terms = await ActiveTermsAsync(context, ids, cancellationToken).ConfigureAwait(false);

        return [.. ids.Where(rows.ContainsKey).Select(id => rows[id]).Select(row => new FoundFile(row.ItemId, row.LocalPath, row.LocalRootPath, row.IsOnDisk, row.Size, row.DisplayName,
            Categories(terms[row.ItemId]), FirstTerm(row.LocalPath, terms[row.ItemId].Select(term => term.Text))))];
    }

    /// <summary>Reads the active terms of the files, each with its category name.</summary>
    internal static async Task<ILookup<ItemId, (string Text, string Category)>> ActiveTermsAsync(CloudSyncDbContext context, List<ItemId> ids, CancellationToken cancellationToken)
        => (await (from link in context.FileLinks.AsNoTracking()
                   where ids.Contains(link.ItemId)
                   join term in context.Terms on link.TermId equals term.Id
                   where term.Status == TermStatus.Active
                   join category in context.Categories on term.CategoryId equals category.Id
                   select new { link.ItemId, term.Text, Category = category.Name }).ToListAsync(cancellationToken).ConfigureAwait(false)).ToLookup(row => row.ItemId, row => (row.Text, row.Category));

    /// <summary>The distinct category names of the terms, in alphabetical order.</summary>
    internal static IReadOnlyList<string> Categories(IEnumerable<(string Text, string Category)> terms) => [.. terms.Select(term => term.Category).Distinct().Order(StringComparer.OrdinalIgnoreCase)];

    // An extension term is one the classifier matched against the file's own extension, which says nothing the name does not.
    internal static Option<string> FirstTerm(RelativePath path, IEnumerable<string> terms)
    {
        var extension = System.IO.Path.GetExtension(path.Value).TrimStart('.');

        return Option.FromNullable(terms.Where(text => !text.TrimStart('.').Equals(extension, StringComparison.OrdinalIgnoreCase)).Order(StringComparer.OrdinalIgnoreCase).FirstOrDefault());
    }
}
