using System.Text.Json;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Transfer;

/// <summary>Exports and imports the vocabulary through the stores.</summary>
/// <param name="categories">Stores categories.</param>
/// <param name="terms">Stores terms.</param>
/// <param name="links">Counts the files of each term.</param>
/// <param name="suggestions">Scans for unreviewed words.</param>
internal sealed class ClassificationTransfer(ICategoryStore categories, ITermStore terms, IFileClassificationStore links, IClassificationSuggestions suggestions) : IClassificationTransfer
{
    /// <inheritdoc />
    public Task<Result<byte[], ClassificationError>> ExportAsync(CancellationToken cancellationToken)
        => categories.ListAsync(cancellationToken)
            .BindAsync(categoryList => terms.ListAsync(cancellationToken)
                .BindAsync(termList => links.GetFileCountsAsync(cancellationToken)
                    .BindAsync(async Task<Result<byte[], ClassificationError>> (counts) => (await suggestions.GetSuggestionsAsync(cancellationToken).ConfigureAwait(false))
                        .Map(found => Write(categoryList, termList, counts, found)))));

    /// <inheritdoc />
    public async Task<Result<ClassificationImportSummary, ClassificationError>> ImportAsync(ReadOnlyMemory<byte> file, CancellationToken cancellationToken)
        => TransferFileReader.Read(file) switch
        {
            Ok<ImportPlan, ClassificationError> plan => await ApplyAsync(plan.Value, cancellationToken).ConfigureAwait(false),
            Fail<ImportPlan, ClassificationError> fail => new Fail<ClassificationImportSummary, ClassificationError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private static byte[] Write(IReadOnlyList<Category> categories, IReadOnlyList<Term> terms, IReadOnlyDictionary<TermId, int> counts, IReadOnlyList<ClassificationSuggestion> suggestions)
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
        var ids = new Dictionary<string, CategoryId>(StringComparer.Ordinal);
        var added = 0;
        foreach (var name in plan.Categories)
        {
            var candidate = new Category(new CategoryId(Guid.NewGuid()), name);
            var stored = await categories.GetOrAddAsync(candidate, cancellationToken).ConfigureAwait(false);
            if (stored is Fail<Category, ClassificationError> fail) return new Fail<ClassificationImportSummary, ClassificationError>(fail.Error);

            ids[name] = ((Ok<Category, ClassificationError>)stored).Value.Id;
            if (ids[name] == candidate.Id) added++;
        }

        return await terms.ListAsync(cancellationToken)
            .BindAsync(existing => MergeAsync(existing, plan.Terms, ids, cancellationToken))
            .BindAsync(changed => Task.FromResult<Result<ClassificationImportSummary, ClassificationError>>(new Ok<ClassificationImportSummary, ClassificationError>(new ClassificationImportSummary(added, changed))))
            .ConfigureAwait(false);
    }

    private async Task<Result<int, ClassificationError>> MergeAsync(IReadOnlyList<Term> existing, IReadOnlyList<PlannedTerm> planned, Dictionary<string, CategoryId> ids, CancellationToken cancellationToken)
    {
        var stored = existing.ToDictionary(term => (term.CategoryId, term.Text));
        var wanted = new Dictionary<(CategoryId, string), PlannedTerm>();
        foreach (var term in planned) wanted[(ids[term.Category], term.Text)] = term;

        List<Term> missing = [];
        var updates = 0;
        foreach (var (key, term) in wanted)
        {
            if (!stored.TryGetValue(key, out var current))
            {
                missing.Add(new Term(new TermId(Guid.NewGuid()), term.Text, key.Item1, term.Source, term.Status));
                continue;
            }

            if (current.Source == term.Source && current.Status == term.Status) continue;

            var updated = await terms.UpdateAsync(current with { Source = term.Source, Status = term.Status }, cancellationToken).ConfigureAwait(false);
            if (updated is Fail<Unit, ClassificationError> fail) return new Fail<int, ClassificationError>(fail.Error);

            updates++;
        }

        return (await terms.AddMissingAsync(missing, cancellationToken).ConfigureAwait(false)).Map(_ => updates + missing.Count);
    }
}
