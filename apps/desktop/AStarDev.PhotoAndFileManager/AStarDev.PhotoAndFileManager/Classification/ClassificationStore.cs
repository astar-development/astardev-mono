using System.Globalization;
using System.Runtime.CompilerServices;
using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.EntityFrameworkCore;

namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>Keeps the categories, the terms and the tags they put on files in the photo index, for every file and not only photos.</summary>
/// <param name="database">The photo index.</param>
internal sealed class ClassificationStore(PhotoDatabase database)
{
    private const string SeedVersionKey = "Classification:SeedVersion";
    private const string ReclassifiedUtcKey = "Classification:ReclassifiedUtc";
    private const string ReclassifiedSeedKey = "Classification:ReclassifiedSeedVersion";
    private const int BatchSize = 1000;

    private long generation;

    /// <summary>Goes up with every change to a category or term, so work done with an older vocabulary can be done again.</summary>
    public long Generation => Interlocked.Read(ref generation);

    /// <summary>Every category, by name.</summary>
    public Task<Result<IReadOnlyList<Category>, ClassificationError>> CategoriesAsync(CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<Category>>(async (context, token) => await context.Categories.AsNoTracking().OrderBy(category => category.Name).ToListAsync(token), cancellationToken);

    /// <summary>Adds a category, or says its name is taken.</summary>
    public Task<Result<Unit, ClassificationError>> AddCategoryAsync(Category category, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
        {
            if (await context.Categories.AnyAsync(row => row.Name == category.Name, token)) return new ClassificationError(ClassificationFailure.CategoryNameTaken, category.Name);

            _ = context.Categories.Add(category);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>The category with this one's name, ignoring case; this one, now stored, when there was none.</summary>
    public Task<Result<Category, ClassificationError>> GetOrAddCategoryAsync(Category category, CancellationToken cancellationToken)
        => ChangeAsync<Category>(async (context, token) =>
        {
            if (await context.Categories.AsNoTracking().SingleOrDefaultAsync(row => row.Name == category.Name, token) is { } stored) return stored;

            _ = context.Categories.Add(category);
            _ = await context.SaveChangesAsync(token);

            return category;
        }, cancellationToken);

    /// <summary>Renames a category, or says it is gone or the name is taken.</summary>
    public Task<Result<Unit, ClassificationError>> RenameCategoryAsync(Guid id, string name, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
        {
            if (await context.Categories.AnyAsync(row => row.Name == name && row.Id != id, token)) return new ClassificationError(ClassificationFailure.CategoryNameTaken, name);

            return await context.Categories.Where(row => row.Id == id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Name, name), token) == 0
                ? new ClassificationError(ClassificationFailure.CategoryNotFound)
                : Unit.Instance;
        }, cancellationToken);

    /// <summary>Removes a category, or says it is gone or still holds terms.</summary>
    public Task<Result<Unit, ClassificationError>> RemoveCategoryAsync(Guid id, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
        {
            if (await context.Terms.AnyAsync(term => term.CategoryId == id, token)) return new ClassificationError(ClassificationFailure.CategoryNotEmpty);

            return await context.Categories.Where(row => row.Id == id).ExecuteDeleteAsync(token) == 0 ? new ClassificationError(ClassificationFailure.CategoryNotFound) : Unit.Instance;
        }, cancellationToken);

    /// <summary>Every term in any status, by text.</summary>
    public Task<Result<IReadOnlyList<Term>, ClassificationError>> TermsAsync(CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<Term>>(async (context, token) => await context.Terms.AsNoTracking().OrderBy(term => term.Text).ThenBy(term => term.CategoryId).ToListAsync(token), cancellationToken);

    /// <summary>Adds a term, or says its category is gone or already has it.</summary>
    public Task<Result<Unit, ClassificationError>> AddTermAsync(Term term, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
        {
            if (await RefusalAsync(context, term, token) is { } refused) return refused;

            _ = context.Terms.Add(term);
            _ = await context.SaveChangesAsync(token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Adds the terms whose category does not have them yet, and leaves the others as they are.</summary>
    public Task<Result<Unit, ClassificationError>> AddMissingTermsAsync(IReadOnlyCollection<Term> terms, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
        {
            var wanted = terms.Select(term => term.CategoryId).Distinct().ToList();
            if (await context.Categories.CountAsync(category => wanted.Contains(category.Id), token) != wanted.Count) return new ClassificationError(ClassificationFailure.CategoryNotFound);

            var rows = JsonSerializer.Serialize(terms.Select(term => new[] { Key(term.Id), term.Text, Key(term.CategoryId), term.Source.ToString(), term.Status.ToString() }));
            _ = await context.Database.ExecuteSqlAsync($"""
                INSERT OR IGNORE INTO Terms (Id, Text, CategoryId, Source, Status)
                SELECT json_extract(value, '$[0]'), json_extract(value, '$[1]'), json_extract(value, '$[2]'), json_extract(value, '$[3]'), json_extract(value, '$[4]') FROM json_each({rows})
                """, token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Changes a term, or says it or its category is gone, or that the category already has the new text.</summary>
    public Task<Result<Unit, ClassificationError>> UpdateTermAsync(Term term, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
        {
            if (await RefusalAsync(context, term, token) is { } refused) return refused;

            return await context.Terms.Where(row => row.Id == term.Id).ExecuteUpdateAsync(setters => setters.SetProperty(row => row.Text, term.Text)
                .SetProperty(row => row.CategoryId, term.CategoryId).SetProperty(row => row.Source, term.Source).SetProperty(row => row.Status, term.Status), token) == 0
                ? new ClassificationError(ClassificationFailure.TermNotFound)
                : Unit.Instance;
        }, cancellationToken);

    /// <summary>Changes a term as the user asks, or says why not. Its tags stay; new text or another category makes it the user's term, anything else keeps its source.</summary>
    /// <param name="id">The term.</param>
    /// <param name="text">Its new text, as typed.</param>
    /// <param name="categoryId">The category it now belongs to.</param>
    /// <param name="ignored">Whether it is kept but never matched.</param>
    public async Task<Result<Unit, ClassificationError>> EditTermAsync(Guid id, string text, Guid categoryId, bool ignored, CancellationToken cancellationToken)
    {
        if (ClassificationText.NormaliseTerm(text) is not Option<string>.Some normalised) return new ClassificationError(ClassificationFailure.TermTextEmpty);

        return await RunAsync<Term>(async (context, token) => await context.Terms.AsNoTracking().SingleOrDefaultAsync(term => term.Id == id, token) is { } stored
                ? stored
                : new ClassificationError(ClassificationFailure.TermNotFound), cancellationToken)
            .BindAsync(stored => UpdateTermAsync(stored with
            {
                Text = normalised.Value,
                CategoryId = categoryId,
                Status = ignored ? TermStatus.Ignored : TermStatus.Active,
                Source = stored.Text == normalised.Value && stored.CategoryId == categoryId ? stored.Source : TermSource.User
            }, cancellationToken));
    }

    /// <summary>Removes a term and every tag with it, or says it is gone.</summary>
    public Task<Result<Unit, ClassificationError>> RemoveTermAsync(Guid id, CancellationToken cancellationToken)
        => ChangeAsync<Unit>(async (context, token) =>
            await context.Terms.Where(row => row.Id == id).ExecuteDeleteAsync(token) == 0 ? new ClassificationError(ClassificationFailure.TermNotFound) : Unit.Instance, cancellationToken);

    /// <summary>One page of the files of any kind that have a term, whoever tagged them and also when the term is ignored, by file name.</summary>
    /// <param name="termId">The term.</param>
    /// <param name="skip">How many files the pages before held.</param>
    /// <param name="take">The most files to return.</param>
    public Task<Result<TermFilesPage, ClassificationError>> FilesOfTermAsync(Guid termId, int skip, int take, CancellationToken cancellationToken)
        => RunAsync<TermFilesPage>(async (context, token) =>
        {
            var total = await context.FileTags.CountAsync(tag => tag.Term.Id == termId, token);
            // Ordered in the narrow search table, whose index holds the names; the wide rows are read for this page only.
            var ids = await context.SearchableFiles.Where(file => context.FileTags.Where(tag => tag.Term.Id == termId).Select(tag => tag.FileKey).Contains(file.FileKey))
                .OrderBy(file => file.Name).ThenBy(file => file.ItemId).Skip(skip).Take(take).Select(file => file.ItemId).ToListAsync(token);
            var files = await context.Photos.IgnoreQueryFilters().Where(file => ids.Contains(file.ItemId)).Select(file => new { file.ItemId, file.RelativePath, file.AccountName })
                .ToDictionaryAsync(file => file.ItemId, file => new TermFile(file.RelativePath, file.AccountName), token);

            return new TermFilesPage(total, [.. ids.Where(files.ContainsKey).Select(id => files[id])]);
        }, cancellationToken);

    /// <summary>One page of every file in the index, in item id order.</summary>
    /// <param name="after">The last item of the previous page; <see langword="null"/> for the first.</param>
    /// <param name="take">The most files to return.</param>
    public Task<Result<IReadOnlyList<ClassifiableFile>, ClassificationError>> FilesAsync(Guid? after, int take, CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<ClassifiableFile>>(async (context, token) =>
        {
            var files = context.Photos.IgnoreQueryFilters();
            if (after is { } last) files = files.Where(file => file.ItemId.CompareTo(last) > 0);

            return await files.OrderBy(file => file.ItemId).Take(take).Select(file => new ClassifiableFile(file.ItemId, file.RelativePath)).ToListAsync(token);
        }, cancellationToken);

    /// <summary>Files that are new or renamed since they were last classified.</summary>
    /// <param name="take">The most files to return.</param>
    public Task<Result<IReadOnlyList<ClassifiableFile>, ClassificationError>> PendingFilesAsync(int take, CancellationToken cancellationToken)
        => RunAsync<IReadOnlyList<ClassifiableFile>>(async (context, token) =>
            await context.Photos.IgnoreQueryFilters().Where(file => file.ClassificationPending).OrderBy(file => file.ItemId).Take(take).Select(file => new ClassifiableFile(file.ItemId, file.RelativePath)).ToListAsync(token), cancellationToken);

    /// <summary>
    /// Replaces the automatic tags of each file and marks it classified. User tags stay as they are.
    /// A file that is gone, or was renamed since its terms were found, is left alone.
    /// </summary>
    public async Task<Result<Unit, ClassificationError>> ReplaceAutomaticTagsAsync(IReadOnlyList<FileTerms> files, CancellationToken cancellationToken)
    {
        foreach (var batch in files.Chunk(BatchSize))
        {
            if (await RunAsync<Unit>((context, token) => ReplaceBatchAsync(context, batch, token), cancellationToken) is Fail<Unit, ClassificationError> failed) return failed;
        }

        return Unit.Instance;
    }

    /// <summary>Tags a file for the user, or says the file or term is gone. An automatic tag with the same term becomes the user's.</summary>
    public Task<Result<Unit, ClassificationError>> AddUserTagAsync(Guid itemId, Guid termId, CancellationToken cancellationToken)
        => RunAsync<Unit>(async (context, token) =>
        {
            if (!await context.Photos.IgnoreQueryFilters().AnyAsync(file => file.ItemId == itemId, token)) return new ClassificationError(ClassificationFailure.FileNotFound);
            if (!await context.Terms.AnyAsync(term => term.Id == termId, token)) return new ClassificationError(ClassificationFailure.TermNotFound);

            // A file or term that went meanwhile gives NULL, which the table refuses.
            _ = await context.Database.ExecuteSqlAsync($"""
                INSERT INTO FileTags (FileKey, TermKey, Origin)
                VALUES ((SELECT FileKey FROM Photos WHERE ItemId = {Key(itemId)}), (SELECT TermKey FROM Terms WHERE Id = {Key(termId)}), 'User')
                ON CONFLICT (FileKey, TermKey) DO UPDATE SET Origin = 'User'
                """, token);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>Removes a tag, whoever added it.</summary>
    /// <returns>Whether the file had it.</returns>
    public Task<Result<bool, ClassificationError>> RemoveTagAsync(Guid itemId, Guid termId, CancellationToken cancellationToken)
        => RunAsync<bool>(async (context, token) => await context.Database.ExecuteSqlAsync($"""
            DELETE FROM FileTags WHERE FileKey = (SELECT FileKey FROM Photos WHERE ItemId = {Key(itemId)}) AND TermKey = (SELECT TermKey FROM Terms WHERE Id = {Key(termId)})
            """, token) > 0, cancellationToken);

    /// <summary>
    /// Tags the files at these paths for the user, all or none. Each term is found by its category's name, ignoring case, and its compared text; a missing one is added as an active external term.
    /// A stored term never changes, and an ignored one is not put on a file. Nothing is added for a path that is not in the index.
    /// </summary>
    /// <returns>The paths that are in the index.</returns>
    public Task<Result<HashSet<string>, ClassificationError>> TagPathsAsync(IReadOnlyList<PathTerms> files, CancellationToken cancellationToken)
        => RunAsync<HashSet<string>>(async (context, token) =>
        {
            // Holds the write lock from the start, so no file can leave the index before it is tagged.
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            var (known, tags) = await FindPathsAsync(context, files, token);
            var added = await AddTagsAsync(context, tags, token);
            await transaction.CommitAsync(token);
            if (added > 0) _ = Interlocked.Increment(ref generation);

            return known;
        }, cancellationToken);

    /// <summary>Removes tags from the files at these paths, whoever added them, all or none. Terms are found as <see cref="TagPathsAsync"/> finds them; they stay, and none is added.</summary>
    /// <returns>The paths that are in the index.</returns>
    public Task<Result<HashSet<string>, ClassificationError>> UntagPathsAsync(IReadOnlyList<PathTerms> files, CancellationToken cancellationToken)
        => RunAsync<HashSet<string>>(async (context, token) =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            var (known, tags) = await FindPathsAsync(context, files, token);
            await RemoveTagsAsync(context, tags, token);
            await transaction.CommitAsync(token);

            return known;
        }, cancellationToken);

    /// <summary>Removes tags from files and then puts others on, all or none, finding terms as <see cref="TagPathsAsync"/> and <see cref="UntagPathsAsync"/> do. A file that left the index is skipped.</summary>
    public Task<Result<Unit, ClassificationError>> ChangeTagsAsync(IReadOnlyList<ItemTerms> remove, IReadOnlyList<ItemTerms> add, CancellationToken cancellationToken)
        => RunAsync<Unit>(async (context, token) =>
        {
            await using var transaction = await context.Database.BeginTransactionAsync(token);
            var storedName = await StoredNamesAsync(context, token);
            await RemoveTagsAsync(context, Rows(remove, storedName), token);
            var added = await AddTagsAsync(context, Rows(add, storedName), token);
            await transaction.CommitAsync(token);
            if (added > 0) _ = Interlocked.Increment(ref generation);

            return Unit.Instance;
        }, cancellationToken);

    /// <summary>How many files each term is on; terms on none are left out.</summary>
    public Task<Result<IReadOnlyDictionary<Guid, int>, ClassificationError>> FileCountsAsync(CancellationToken cancellationToken)
        => RunAsync<IReadOnlyDictionary<Guid, int>>(async (context, token) =>
            await context.TermFileCounts().ToDictionaryAsync(row => row.TermId, row => row.Count, token), cancellationToken);

    /// <summary>The version of the seed last applied; none when none was.</summary>
    public Task<Result<Option<string>, ClassificationError>> SeedVersionAsync(CancellationToken cancellationToken)
        => RunAsync<Option<string>>(async (context, token) => Option.FromNullable((await SettingsAsync(context, token)).GetValueOrDefault(SeedVersionKey)), cancellationToken);

    /// <summary>Records the version of the seed just applied.</summary>
    public Task<Result<Unit, ClassificationError>> SaveSeedVersionAsync(string version, CancellationToken cancellationToken)
        => RunAsync<Unit>((context, token) => SaveSettingsAsync(context, new() { [SeedVersionKey] = version }, token), cancellationToken);

    /// <summary>The last reclassify that finished; none when none did.</summary>
    public Task<Result<Option<ReclassifyRun>, ClassificationError>> LastReclassifyAsync(CancellationToken cancellationToken)
        => RunAsync<Option<ReclassifyRun>>(async (context, token) =>
        {
            var saved = await SettingsAsync(context, token);

            return saved.TryGetValue(ReclassifiedSeedKey, out var seed) && DateTimeOffset.TryParse(saved.GetValueOrDefault(ReclassifiedUtcKey), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var completed)
                ? Option.Some(new ReclassifyRun(completed, seed))
                : Option.None<ReclassifyRun>();
        }, cancellationToken);

    /// <summary>Records a reclassify that finished.</summary>
    public Task<Result<Unit, ClassificationError>> SaveReclassifyAsync(ReclassifyRun run, CancellationToken cancellationToken)
        => RunAsync<Unit>((context, token) => SaveSettingsAsync(context, new()
        {
            [ReclassifiedUtcKey] = run.CompletedUtc.ToString("O", CultureInfo.InvariantCulture), [ReclassifiedSeedKey] = run.SeedVersion
        }, token), cancellationToken);

    // EF stores a Guid as upper-case text.
    private static string Key(Guid id) => id.ToString().ToUpperInvariant();

    // The paths in the index, and a row of item id, category name as stored and compared text for each of their tags. Two items can share a path.
    // shortcut: a file CloudSync replaced or moved since the last index sync still counts, and its tags go with the old item; compare it with the file on disk if tags go missing.
    private static async Task<(HashSet<string> Known, List<string[]> Tags)> FindPathsAsync(PhotoIndexDbContext context, IReadOnlyList<PathTerms> files, CancellationToken cancellationToken)
    {
        // Found by file name, which has an index; the local path has none. EF.Parameter sends one JSON value, however many names there are.
        var paths = files.Select(file => file.Path).ToHashSet();
        var names = paths.Select(Path.GetFileName).Distinct().ToList();
        var items = (await context.SearchableFiles.Where(file => EF.Parameter(names).Contains(file.Name))
            .Join(context.Photos.IgnoreQueryFilters(), file => file.ItemId, photo => photo.ItemId, (_, photo) => new { photo.ItemId, photo.LocalPath })
            .Where(photo => photo.LocalPath != null).ToListAsync(cancellationToken))
            // CloudSync builds the path on the sync root as the user gave it, which can hold a "..".
            .Select(photo => (photo.ItemId, Path: Path.GetFullPath(photo.LocalPath!))).Where(photo => paths.Contains(photo.Path)).ToLookup(photo => photo.Path, photo => photo.ItemId);
        var tags = Rows([.. files.SelectMany(file => items[file.Path], (file, item) => new ItemTerms(item, file.Terms))], await StoredNamesAsync(context, cancellationToken));

        return ([.. items.Select(item => item.Key)], tags);
    }

    // A row of item id, category name as stored and compared text for each usable term.
    private static List<string[]> Rows(IReadOnlyList<ItemTerms> files, Func<string, string> storedName)
        => [.. files.SelectMany(file => file.Terms.Where(term => !string.IsNullOrWhiteSpace(term.Category)), (file, term) => (Item: Key(file.ItemId), Category: term.Category.Trim(), Text: ClassificationText.NormaliseTerm(term.Text)))
            .Where(tag => tag.Text is Option<string>.Some).Select(tag => new[] { tag.Item, storedName(tag.Category), ((Option<string>.Some)tag.Text).Value })];

    // SQLite ignores the case of ASCII letters only, so É and é are matched here. The first spelling of a new category is the one kept.
    private static async Task<Func<string, string>> StoredNamesAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        var categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in await context.Categories.Select(category => category.Name).ToListAsync(cancellationToken)) _ = categories.TryAdd(name, name);

        return name => categories.TryAdd(name, name) ? name : categories[name];
    }

    // Returns how many categories and terms were added.
    private static async Task<int> AddTagsAsync(PhotoIndexDbContext context, List<string[]> tags, CancellationToken token)
    {
        var terms = JsonSerializer.Serialize(tags.Select(tag => (tag[1], tag[2])).Distinct().Select(term => new[] { Key(Guid.NewGuid()), term.Item1, Key(Guid.NewGuid()), term.Item2 }));
        var added = await context.Database.ExecuteSqlAsync($"INSERT OR IGNORE INTO Categories (Id, Name) SELECT json_extract(value, '$[0]'), json_extract(value, '$[1]') FROM json_each({terms})", token);
        added += await context.Database.ExecuteSqlAsync($"""
            INSERT OR IGNORE INTO Terms (Id, Text, CategoryId, Source, Status)
            SELECT json_extract(value, '$[2]'), json_extract(value, '$[3]'), Categories.Id, 'External', 'Active' FROM json_each({terms}) JOIN Categories ON Categories.Name = json_extract(value, '$[1]')
            """, token);
        _ = await context.Database.ExecuteSqlAsync($"""
            INSERT INTO FileTags (FileKey, TermKey, Origin)
            SELECT Photos.FileKey, Terms.TermKey, 'User' FROM json_each({JsonSerializer.Serialize(tags)})
            JOIN Photos ON Photos.ItemId = json_extract(value, '$[0]') JOIN Categories ON Categories.Name = json_extract(value, '$[1]') JOIN Terms ON Terms.CategoryId = Categories.Id AND Terms.Text = json_extract(value, '$[2]')
            WHERE Terms.Status = 'Active' ON CONFLICT (FileKey, TermKey) DO UPDATE SET Origin = 'User'
            """, token);

        return added;
    }

    private static async Task RemoveTagsAsync(PhotoIndexDbContext context, List<string[]> tags, CancellationToken token)
    {
        _ = await context.Database.ExecuteSqlAsync($"""
            DELETE FROM FileTags WHERE (FileKey, TermKey) IN (SELECT Photos.FileKey, Terms.TermKey FROM json_each({JsonSerializer.Serialize(tags)})
            JOIN Photos ON Photos.ItemId = json_extract(value, '$[0]') JOIN Categories ON Categories.Name = json_extract(value, '$[1]') JOIN Terms ON Terms.CategoryId = Categories.Id AND Terms.Text = json_extract(value, '$[2]'))
            """, token);
    }

    private static async Task<ClassificationError?> RefusalAsync(PhotoIndexDbContext context, Term term, CancellationToken cancellationToken)
    {
        if (!await context.Categories.AnyAsync(category => category.Id == term.CategoryId, cancellationToken)) return new ClassificationError(ClassificationFailure.CategoryNotFound);

        return await context.Terms.AnyAsync(row => row.CategoryId == term.CategoryId && row.Text == term.Text && row.Id != term.Id, cancellationToken)
            ? new ClassificationError(ClassificationFailure.TermTaken, term.Text)
            : null;
    }

    private static async Task<Result<Unit, ClassificationError>> ReplaceBatchAsync(PhotoIndexDbContext context, FileTerms[] batch, CancellationToken cancellationToken)
    {
        var ids = batch.Select(file => file.File.ItemId).ToList();
        // Holds the write lock from the start, so no rename can slip in between the check of the path and the write.
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        var paths = await context.Photos.IgnoreQueryFilters().Where(file => ids.Contains(file.ItemId)).Select(file => new { file.ItemId, file.RelativePath })
            .ToDictionaryAsync(file => file.ItemId, file => file.RelativePath, cancellationToken);
        var current = batch.Where(file => paths.GetValueOrDefault(file.File.ItemId) == file.File.Path).ToList();
        var held = (await (from file in context.SearchableFiles where ids.Contains(file.ItemId) join tag in context.FileTags on file.FileKey equals tag.FileKey select new { file.ItemId, TermId = tag.Term.Id, tag.Origin })
            .ToListAsync(cancellationToken)).ToLookup(tag => tag.ItemId);
        List<string[]> remove = [];
        List<string[]> add = [];
        foreach (var (file, termIds) in current)
        {
            var tags = held[file.ItemId].ToDictionary(tag => tag.TermId, tag => tag.Origin);
            remove.AddRange(tags.Where(tag => tag.Value == TagOrigin.Automatic && !termIds.Contains(tag.Key)).Select(tag => new[] { Key(file.ItemId), Key(tag.Key) }));
            add.AddRange(termIds.Where(termId => !tags.ContainsKey(termId)).Select(termId => new[] { Key(file.ItemId), Key(termId) }));
        }

        if (remove.Count > 0)
        {
            _ = await context.Database.ExecuteSqlAsync($"""
                DELETE FROM FileTags WHERE Origin = 'Automatic' AND (FileKey, TermKey) IN (SELECT Photos.FileKey, Terms.TermKey FROM json_each({JsonSerializer.Serialize(remove)})
                JOIN Photos ON Photos.ItemId = json_extract(value, '$[0]') JOIN Terms ON Terms.Id = json_extract(value, '$[1]'))
                """, cancellationToken);
        }

        if (add.Count > 0)
        {
            // The join drops a term the user removed meanwhile.
            _ = await context.Database.ExecuteSqlAsync($"""
                INSERT OR IGNORE INTO FileTags (FileKey, TermKey, Origin)
                SELECT Photos.FileKey, Terms.TermKey, 'Automatic' FROM json_each({JsonSerializer.Serialize(add)}) AS tag JOIN Photos ON Photos.ItemId = json_extract(tag.value, '$[0]') JOIN Terms ON Terms.Id = json_extract(tag.value, '$[1]')
                """, cancellationToken);
        }

        var classified = current.ConvertAll(file => file.File.ItemId);
        _ = await context.Photos.IgnoreQueryFilters().Where(file => classified.Contains(file.ItemId) && file.ClassificationPending)
            .ExecuteUpdateAsync(setters => setters.SetProperty(file => file.ClassificationPending, false), cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return Unit.Instance;
    }

    private static Task<Dictionary<string, string>> SettingsAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
        => context.Settings.AsNoTracking().Where(setting => setting.Key.StartsWith("Classification:")).ToDictionaryAsync(setting => setting.Key, setting => setting.Value, cancellationToken);

    private static async Task<Result<Unit, ClassificationError>> SaveSettingsAsync(PhotoIndexDbContext context, Dictionary<string, string> values, CancellationToken cancellationToken)
    {
        foreach (var (key, value) in values)
        {
            var setting = await context.Settings.FirstOrDefaultAsync(row => row.Key == key, cancellationToken) ?? context.Settings.Add(new PhotoIndexSetting { Key = key }).Entity;
            setting.Value = value;
        }

        _ = await context.SaveChangesAsync(cancellationToken);

        return Unit.Instance;
    }

    private async Task<Result<T, ClassificationError>> ChangeAsync<T>(
        Func<PhotoIndexDbContext, CancellationToken, Task<Result<T, ClassificationError>>> change, CancellationToken cancellationToken, [CallerMemberName] string operation = "")
    {
        var result = await RunAsync(change, cancellationToken, operation);
        if (result is Ok<T, ClassificationError>) _ = Interlocked.Increment(ref generation);

        return result;
    }

    private async Task<Result<T, ClassificationError>> RunAsync<T>(
        Func<PhotoIndexDbContext, CancellationToken, Task<Result<T, ClassificationError>>> work, CancellationToken cancellationToken, [CallerMemberName] string operation = "")
        => await database.ReadAsync(work, cancellationToken, operation) switch
        {
            Ok<Result<T, ClassificationError>, string> done => done.Value,
            Fail<Result<T, ClassificationError>, string> failed => new ClassificationError(ClassificationFailure.Storage, failed.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
}
