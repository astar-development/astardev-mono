using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Search;

/// <summary>Finds files in the photo and file manager's own index, so search works while CloudSync is stopped.</summary>
/// <param name="database">The photo index.</param>
/// <param name="localisation">The texts.</param>
internal sealed class IndexFileSearch(PhotoDatabase database, LocalisationService localisation) : IFileSearch
{
    private const string NameMatches = "name_matches";

    /// <inheritdoc/>
    public async Task<Result<SearchOptions, string>> OptionsAsync(CancellationToken cancellationToken)
        // SQLite blocks the thread it runs on, and the screen asks from the UI thread.
        => (await Task.Run(() => database.ReadAsync(async (context, token) =>
        {
            var counts = await context.FileTags.GroupBy(tag => tag.TermId).Select(tags => new { tags.Key, Count = tags.Count() }).ToDictionaryAsync(row => row.Key, row => row.Count, token);
            var terms = (await context.Terms.AsNoTracking().Where(term => term.Status == TermStatus.Active).OrderBy(term => term.Text).ToListAsync(token))
                .Where(term => counts.ContainsKey(term.Id)).ToLookup(term => term.CategoryId, term => new SearchTermView(term.Id, term.Text, counts[term.Id]));
            var categories = await context.Categories.AsNoTracking().OrderBy(category => category.Name).ToListAsync(token);

            return new SearchOptions(await AccountsAsync(context, token), [.. categories.Where(category => terms.Contains(category.Id)).Select(category => new SearchCategoryView(category.Id, category.Name, [.. terms[category.Id]]))]);
        }, cancellationToken), cancellationToken)).MapError(Failed);

    /// <inheritdoc/>
    public async Task<Result<FileSearchPage, string>> SearchAsync(FileSearchCriteria criteria, int skip, int take, CancellationToken cancellationToken)
    {
        // Counted while the page is read, as each can take over half a second; SQLite blocks the thread it runs on, so each needs its own.
        var counting = Task.Run(() => database.ReadAsync(async (context, token) => await (await MatchesAsync(context, criteria, token)).CountAsync(token), cancellationToken), cancellationToken);
        var page = await Task.Run(() => database.ReadAsync(async (context, token) =>
        {
            var ids = await Order(await MatchesAsync(context, criteria, token), criteria).Skip(skip).Take(take).Select(file => file.ItemId).ToListAsync(token);
            var categories = await CategoriesAsync(context, ids, token);

            return (Next: skip + ids.Count, Files: await FoundAsync(context, ids, id => [.. categories[id]], token));
        }, cancellationToken), cancellationToken);
        var counted = await counting;

        return counted.Bind(total => page.Map(found => new FileSearchPage(found.Files, total, found.Next, found.Next > skip && found.Next < total))).MapError(Failed);
    }

    /// <summary>The accounts that hold a file, by name.</summary>
    internal static async Task<IReadOnlyList<AccountOption>> AccountsAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        List<AccountOption> accounts = [];
        foreach (var id in await context.SearchableFiles.Select(file => file.AccountId).Distinct().ToListAsync(cancellationToken))
        {
            var name = await (from file in context.SearchableFiles where file.AccountId == id join photo in context.Photos.IgnoreQueryFilters() on file.ItemId equals photo.ItemId select photo.AccountName).FirstOrDefaultAsync(cancellationToken);
            if (name is not null) accounts.Add(new AccountOption(id, name));
        }

        return [.. accounts.OrderBy(account => account.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>The indexed files with these ids, in their order, leaving out those no longer indexed.</summary>
    internal static async Task<List<FoundFile>> FoundAsync(PhotoIndexDbContext context, List<Guid> ids, Func<Guid, IReadOnlyList<string>> categories, CancellationToken cancellationToken)
    {
        var photos = await context.Photos.IgnoreQueryFilters().AsNoTracking().Where(photo => ids.Contains(photo.ItemId)).ToDictionaryAsync(photo => photo.ItemId, cancellationToken);
        var marks = await context.PhotoMarks.AsNoTracking().Where(mark => ids.Contains(mark.ItemId)).ToDictionaryAsync(mark => mark.ItemId, cancellationToken);

        return [.. ids.Where(photos.ContainsKey).Select(id => new FoundFile(photos[id], marks.GetValueOrDefault(id), categories(id)))];
    }

    private string Failed(string reason) => localisation.Format(PhotoManagerText.SearchFailed, ("reason", reason));

    private static async Task<IQueryable<SearchableFile>> MatchesAsync(PhotoIndexDbContext context, FileSearchCriteria criteria, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);

        return await WithTermTextAsync(context, await WithTermIdsAsync(context, Filter(context, criteria), criteria.TermIds, cancellationToken), criteria, cancellationToken);
    }

    private static IQueryable<SearchableFile> Filter(PhotoIndexDbContext context, FileSearchCriteria criteria)
    {
        var files = Named(context, criteria.Name, criteria.IncludeFolders).AsNoTracking();
        if (criteria.PhotosOnly) files = files.Where(file => file.Kind == FileKind.Image);
        if (criteria.AccountId is { } account) files = files.Where(file => file.AccountId == account);
        if (criteria.SmallestSize is { } smallest) files = files.Where(file => file.Size >= smallest);
        if (criteria.LargestSize is { } largest) files = files.Where(file => file.Size <= largest);
        // Times are stored as numbers that only compare right at the same offset.
        if (criteria.ModifiedFrom?.ToUniversalTime() is { } from) files = files.Where(file => file.ModifiedUtc >= from);
        if (criteria.ModifiedBefore?.ToUniversalTime() is { } before) files = files.Where(file => file.ModifiedUtc < before);
        if (criteria.TakenFrom is { } takenFrom) files = files.Where(file => file.DateTaken >= takenFrom);
        if (criteria.TakenBefore is { } takenBefore) files = files.Where(file => file.DateTaken < takenBefore);

        return files;
    }

    // SQLite folds neither accents nor non-ASCII case, so .NET compares, through a function that holds this search's words.
    private static IQueryable<SearchableFile> Named(PhotoIndexDbContext context, string name, bool includeFolders)
    {
        var words = TextMatch.Words(name);
        if (words.Length == 0) return context.SearchableFiles;

        ((SqliteConnection)context.Database.GetDbConnection()).CreateFunction(NameMatches, (string value) => TextMatch.ContainsEveryWord(value, words), isDeterministic: true);

        return includeFolders ? context.SearchableFiles.FromSql($"SELECT * FROM FileSearch WHERE name_matches(Path)") : context.SearchableFiles.FromSql($"SELECT * FROM FileSearch WHERE name_matches(Name)");
    }

    private static async Task<IQueryable<SearchableFile>> WithTermIdsAsync(PhotoIndexDbContext context, IQueryable<SearchableFile> files, IReadOnlyList<Guid> termIds, CancellationToken cancellationToken)
    {
        if (termIds.Count == 0) return files;

        var chosen = await context.Terms.AsNoTracking().Where(term => termIds.Contains(term.Id)).ToListAsync(cancellationToken);
        if (chosen.Count == 0) return files.Where(_ => false);

        foreach (var category in chosen.GroupBy(term => term.CategoryId)) files = TaggedWith(context, files, [.. category.Where(term => term.Status == TermStatus.Active).Select(term => term.Id)]);

        return files;
    }

    // Terms are few next to files, so .NET matches their text with the same folding as the name filter.
    private static async Task<IQueryable<SearchableFile>> WithTermTextAsync(PhotoIndexDbContext context, IQueryable<SearchableFile> files, FileSearchCriteria criteria, CancellationToken cancellationToken)
    {
        var folded = TextMatch.Fold(criteria.Term.Trim());
        if (folded.Length == 0) return files;

        var active = await context.Terms.AsNoTracking().Where(term => term.Status == TermStatus.Active).Select(term => new { term.Id, term.Text }).ToListAsync(cancellationToken);

        return TaggedWith(context, files, [.. active.Where(term => TextMatch.TermMatches(term.Text, folded, criteria.TermInsideWords)).Select(term => term.Id)]);
    }

    private static IQueryable<SearchableFile> TaggedWith(PhotoIndexDbContext context, IQueryable<SearchableFile> files, List<Guid> termIds)
        => files.Where(file => context.FileTags.Where(tag => termIds.Contains(tag.TermId)).Select(tag => tag.ItemId).Contains(file.ItemId));

    private static IQueryable<SearchableFile> Order(IQueryable<SearchableFile> files, FileSearchCriteria criteria) => (criteria.Sort, criteria.Descending) switch
    {
        (FileSearchSort.Size, false) => files.OrderBy(file => file.Size).ThenBy(file => file.ItemId),
        (FileSearchSort.Size, true) => files.OrderByDescending(file => file.Size).ThenByDescending(file => file.ItemId),
        (FileSearchSort.Modified, false) => files.OrderBy(file => file.ModifiedUtc).ThenBy(file => file.ItemId),
        (FileSearchSort.Modified, true) => files.OrderByDescending(file => file.ModifiedUtc).ThenByDescending(file => file.ItemId),
        (FileSearchSort.Category, false) => files.OrderBy(file => file.Uncategorised).ThenBy(file => file.Category).ThenBy(file => file.Name).ThenBy(file => file.ItemId),
        (FileSearchSort.Category, true) => files.OrderBy(file => file.Uncategorised).ThenByDescending(file => file.Category).ThenByDescending(file => file.Name).ThenByDescending(file => file.ItemId),
        (_, false) => files.OrderBy(file => file.Name).ThenBy(file => file.ItemId),
        (_, true) => files.OrderByDescending(file => file.Name).ThenByDescending(file => file.ItemId)
    };

    private static async Task<ILookup<Guid, string>> CategoriesAsync(PhotoIndexDbContext context, List<Guid> ids, CancellationToken cancellationToken)
        => (await (from tag in context.FileTags
                   where ids.Contains(tag.ItemId)
                   join term in context.Terms on tag.TermId equals term.Id
                   where term.Status == TermStatus.Active
                   join category in context.Categories on term.CategoryId equals category.Id
                   select new { tag.ItemId, category.Name }).Distinct().ToListAsync(cancellationToken))
            .OrderBy(row => row.Name, StringComparer.OrdinalIgnoreCase).ToLookup(row => row.ItemId, row => row.Name);
}
