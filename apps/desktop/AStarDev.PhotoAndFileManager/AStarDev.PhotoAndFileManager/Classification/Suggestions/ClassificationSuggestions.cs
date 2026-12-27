using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;

namespace AStarDev.PhotoAndFileManager.Classification.Suggestions;

/// <summary>Finds words in the indexed paths that could become terms, and keeps the user's decision on each.</summary>
/// <param name="store">Holds the files and terms.</param>
internal sealed class ClassificationSuggestions(ClassificationStore store) : IDisposable
{
    private const int PageSize = 5000;

    private readonly SemaphoreSlim writeGate = new(1, 1);

    /// <summary>Reads every indexed path for words that are not terms in any status and not common English words.</summary>
    /// <returns>The words, most files first, then alphabetically; or why the paths or terms could not be read.</returns>
    public async Task<Result<IReadOnlyList<ClassificationSuggestion>, ClassificationError>> FindAsync(CancellationToken cancellationToken)
    {
        var stored = await store.TermsAsync(cancellationToken);
        if (stored is Fail<IReadOnlyList<Term>, ClassificationError> unread) return unread.Error;

        var known = ((Ok<IReadOnlyList<Term>, ClassificationError>)stored).Value.Select(term => ClassificationTokeniser.Tokenise(term.Text)).Where(tokens => tokens.Count == 1).Select(tokens => tokens[0]).ToHashSet(StringComparer.Ordinal);
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        Guid? after = null;
        while (true)
        {
            var page = await store.FilesAsync(after, PageSize, cancellationToken);
            if (page is Fail<IReadOnlyList<ClassifiableFile>, ClassificationError> failed) return failed.Error;

            var files = ((Ok<IReadOnlyList<ClassifiableFile>, ClassificationError>)page).Value;
            foreach (var word in files.SelectMany(file => SuggestionWords.Split(file.Path))) counts[word] = counts.GetValueOrDefault(word) + 1;
            if (files.Count < PageSize) break;

            after = files[^1].ItemId;
        }

        return counts.Where(word => !known.Contains(ClassificationTokeniser.Tokenise(word.Key)[0]) && !WordLists.IsCommon(word.Key))
            .OrderByDescending(word => word.Value).ThenBy(word => word.Key, StringComparer.Ordinal)
            .Select(word => new ClassificationSuggestion(word.Key, word.Value, WordLists.IsFirstName(word.Key) ? SuggestionHint.FirstName : SuggestionHint.Plain)).ToList();
    }

    /// <summary>Makes a word an active user term of a category.</summary>
    /// <returns>The term; or why it was refused.</returns>
    public Task<Result<Term, ClassificationError>> PromoteAsync(string word, Guid categoryId, CancellationToken cancellationToken)
        => DecideAsync(word, categoryId, TermSource.User, existing => existing is { Status: TermStatus.Active, Source: not TermSource.Suggested }
            ? existing
            : existing with { Source = TermSource.User, Status = TermStatus.Active }, TermStatus.Active, cancellationToken);

    /// <summary>Keeps a word as an ignored term, so it is never suggested again.</summary>
    /// <returns>The term; or why it was refused.</returns>
    public Task<Result<Term, ClassificationError>> IgnoreAsync(string word, Guid categoryId, CancellationToken cancellationToken)
        => DecideAsync(word, categoryId, TermSource.Suggested, existing => existing with { Status = TermStatus.Ignored }, TermStatus.Ignored, cancellationToken);

    /// <inheritdoc/>
    public void Dispose() => writeGate.Dispose();

    private async Task<Result<Term, ClassificationError>> DecideAsync(
        string word, Guid categoryId, TermSource source, Func<Term, Term> change, TermStatus status, CancellationToken cancellationToken)
    {
        if (ClassificationText.NormaliseTerm(word) is not Option<string>.Some text) return new ClassificationError(ClassificationFailure.TermTextEmpty, word);

        await writeGate.WaitAsync(cancellationToken);
        try
        {
            return await store.TermsAsync(cancellationToken).BindAsync(async Task<Result<Term, ClassificationError>> (terms) =>
            {
                var existing = terms.FirstOrDefault(term => term.CategoryId == categoryId && term.Text == text.Value);
                var wanted = existing is null ? new Term(Guid.NewGuid(), text.Value, categoryId, source, status) : change(existing);
                if (wanted == existing) return wanted;

                return (existing is null ? await store.AddTermAsync(wanted, cancellationToken) : await store.UpdateTermAsync(wanted, cancellationToken)).Map(_ => wanted);
            });
        }
        finally
        {
            _ = writeGate.Release();
        }
    }
}
