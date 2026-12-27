using System.Text.Json;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Suggestions;

namespace AStarDev.PhotoAndFileManager.Classification.Transfer;

/// <summary>Exports the vocabulary to a file and imports one, also one CloudSync wrote.</summary>
/// <param name="store">Holds the categories, terms and tags.</param>
/// <param name="suggestions">Finds the unreviewed words.</param>
internal sealed class ClassificationTransfer(ClassificationStore store, ClassificationSuggestions suggestions)
{
    /// <summary>Writes every category, term and unreviewed suggestion with their file counts.</summary>
    /// <returns>The file's JSON; or why the vocabulary could not be read.</returns>
    public Task<Result<byte[], ClassificationError>> ExportAsync(CancellationToken cancellationToken)
        => store.CategoriesAsync(cancellationToken)
            .BindAsync(categories => store.TermsAsync(cancellationToken)
                .BindAsync(terms => store.FileCountsAsync(cancellationToken)
                    .BindAsync(async Task<Result<byte[], ClassificationError>> (counts) => (await suggestions.FindAsync(cancellationToken)).Map(found => Write(categories, terms, counts, found)))));

    /// <summary>Checks the whole file, then adds its missing categories and terms and takes its source and status for the others. Deletes nothing and reclassifies nothing.</summary>
    /// <param name="file">The JSON to import.</param>
    /// <returns>What was added and updated; or why nothing was changed.</returns>
    public async Task<Result<ClassificationImportSummary, ClassificationError>> ImportAsync(ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
        => await TransferFileReader.Read(file).BindAsync(plan => ApplyAsync(plan, cancellationToken));

    private static byte[] Write(IReadOnlyList<Category> categories, IReadOnlyList<Term> terms, IReadOnlyDictionary<Guid, int> counts, IReadOnlyList<ClassificationSuggestion> suggestions)
    {
        var names = categories.ToDictionary(category => category.Id, category => category.Name);

        return JsonSerializer.SerializeToUtf8Bytes(
            new ExportedFile(
                TransferFileReader.Version,
                [.. categories.Select(category => new TransferCategory(category.Name))],
                [.. terms.Select(term => new ExportedTerm(term.Text, names[term.CategoryId], term.Source.ToString(), term.Status.ToString(), counts.GetValueOrDefault(term.Id)))],
                [.. suggestions.Select(suggestion => new ExportedSuggestion(suggestion.Word, suggestion.FileCount, suggestion.Hint == SuggestionHint.FirstName))]),
            TransferFileReader.Options);
    }

    private async Task<Result<ClassificationImportSummary, ClassificationError>> ApplyAsync(ImportPlan plan, CancellationToken cancellationToken)
    {
        var ids = new Dictionary<string, Guid>(StringComparer.Ordinal);
        var added = 0;
        foreach (var name in plan.Categories)
        {
            var candidate = new Category(Guid.NewGuid(), name);
            var stored = await store.GetOrAddCategoryAsync(candidate, cancellationToken);
            if (stored is Fail<Category, ClassificationError> fail) return new Fail<ClassificationImportSummary, ClassificationError>(fail.Error);

            ids[name] = ((Ok<Category, ClassificationError>)stored).Value.Id;
            if (ids[name] == candidate.Id) added++;
        }

        return (await store.TermsAsync(cancellationToken).BindAsync(existing => MergeAsync(existing, plan.Terms, ids, cancellationToken))).Map(changed => new ClassificationImportSummary(added, changed));
    }

    private async Task<Result<int, ClassificationError>> MergeAsync(IReadOnlyList<Term> existing, IReadOnlyList<PlannedTerm> planned, Dictionary<string, Guid> ids, CancellationToken cancellationToken)
    {
        var stored = existing.ToDictionary(term => (term.CategoryId, term.Text));
        var wanted = new Dictionary<(Guid, string), PlannedTerm>();
        foreach (var term in planned) wanted[(ids[term.Category], term.Text)] = term;

        List<Term> missing = [];
        var updates = 0;
        foreach (var (key, term) in wanted)
        {
            if (!stored.TryGetValue(key, out var current))
            {
                missing.Add(new Term(Guid.NewGuid(), term.Text, key.Item1, term.Source, term.Status));
                continue;
            }

            if (current.Source == term.Source && current.Status == term.Status) continue;

            var updated = await store.UpdateTermAsync(current with { Source = term.Source, Status = term.Status }, cancellationToken);
            if (updated is Fail<Unit, ClassificationError> fail) return new Fail<int, ClassificationError>(fail.Error);

            updates++;
        }

        return (await store.AddMissingTermsAsync(missing, cancellationToken)).Map(_ => updates + missing.Count);
    }
}
