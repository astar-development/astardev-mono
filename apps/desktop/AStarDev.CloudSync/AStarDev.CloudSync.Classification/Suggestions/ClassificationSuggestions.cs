using System.Collections.Immutable;
using AStarDev.CloudSync.Classification;
using AStarDev.CloudSync.Classification.Engine;
using AStarDev.CloudSync.Classification.Vocabularies;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification.Suggestions;

/// <summary>Suggests terms from the words in file paths.</summary>
/// <param name="files">Lists the stored files.</param>
/// <param name="terms">Stores terms.</param>
/// <param name="knownWords">The common-word list.</param>
/// <param name="firstNames">The first-name list.</param>
/// <param name="vocabulary">Told to reload after a term changed.</param>
internal sealed class ClassificationSuggestions(IClassifiableFileSource files, ITermStore terms, IKnownWordList knownWords, IFirstNameList firstNames, IClassificationVocabularyProvider vocabulary) : IClassificationSuggestions, IDisposable
{
    private const int PageSize = 5000;

    private readonly SemaphoreSlim writeGate = new(1, 1);

    /// <inheritdoc />
    public void Dispose() => writeGate.Dispose();

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<ClassificationSuggestion>, ClassificationError>> GetSuggestionsAsync(CancellationToken cancellationToken)
        => (await terms.ListAsync(cancellationToken).MapErrorAsync(_ => Unreadable("terms"))
            .BindAsync(storedTerms => CountAsync(Option.None<ItemId>(), ImmutableDictionary.Create<string, int>(StringComparer.Ordinal), KnownTokens(storedTerms), cancellationToken))
            .ConfigureAwait(false))
            .Map(Rank);

    private static ImmutableHashSet<string> KnownTokens(IReadOnlyList<Term> storedTerms)
        => storedTerms.Select(term => ClassificationTokeniser.Tokenise(term.Text)).Where(tokens => tokens.Count == 1).Select(tokens => tokens[0]).ToImmutableHashSet(StringComparer.Ordinal);

    private Task<Result<ImmutableDictionary<string, int>, ClassificationError>> CountAsync(Option<ItemId> after, ImmutableDictionary<string, int> counts, ImmutableHashSet<string> knownTokens, CancellationToken cancellationToken)
        => files.GetPageAsync(after.ToNullable(), PageSize, cancellationToken).MapErrorAsync(_ => Unreadable("files"))
            .BindAsync(loaded => loaded.Count < PageSize
                ? Task.FromResult<Result<ImmutableDictionary<string, int>, ClassificationError>>(new Ok<ImmutableDictionary<string, int>, ClassificationError>(Counted(counts, loaded, knownTokens)))
                : CountAsync(Option.Some(loaded[^1].ItemId), Counted(counts, loaded, knownTokens), knownTokens, cancellationToken));

    private ImmutableDictionary<string, int> Counted(ImmutableDictionary<string, int> counts, IReadOnlyList<ClassifiableFile> page, ImmutableHashSet<string> knownTokens)
        => page.SelectMany(file => SuggestionWords.Split(file.Path.Value)).Where(word => !IsKnown(word, knownTokens)).GroupBy(word => word, StringComparer.Ordinal)
            .Aggregate(counts, (sofar, group) => sofar.SetItem(group.Key, sofar.GetValueOrDefault(group.Key) + group.Count()));

    private static ClassificationError Unreadable(string what) => new StorageFailed($"The {what} could not be read");

    /// <inheritdoc />
    public Task<Result<Term, ClassificationError>> PromoteAsync(string word, CategoryId categoryId, CancellationToken cancellationToken) => WriteAsync(word, categoryId, Promote, cancellationToken);

    /// <inheritdoc />
    public Task<Result<Term, ClassificationError>> IgnoreAsync(string word, CategoryId categoryId, CancellationToken cancellationToken) => WriteAsync(word, categoryId, Ignore, cancellationToken);

    private static Option<Term> Promote(Option<Term> existing, Term candidate)
        => existing.Match(
            found => found is { Status: TermStatus.Active, Source: not TermSource.Suggested } ? Option.None<Term>() : Option.Some(found with { Source = TermSource.User, Status = TermStatus.Active }),
            () => Option.Some(candidate with { Source = TermSource.User, Status = TermStatus.Active }));

    private static Option<Term> Ignore(Option<Term> existing, Term candidate)
        => existing.Match(
            found => found.Status == TermStatus.Ignored ? Option.None<Term>() : Option.Some(found with { Status = TermStatus.Ignored }),
            () => Option.Some(candidate with { Source = TermSource.Suggested, Status = TermStatus.Ignored }));

    private bool IsKnown(string word, ImmutableHashSet<string> knownTokens) => knownTokens.Contains(ClassificationTokeniser.Tokenise(word)[0]) || knownWords.Contains(word);

    private IReadOnlyList<ClassificationSuggestion> Rank(ImmutableDictionary<string, int> counts) =>
        [.. counts.OrderByDescending(pair => pair.Value).ThenBy(pair => pair.Key, StringComparer.Ordinal).Select(pair => new ClassificationSuggestion(pair.Key, pair.Value, firstNames.Contains(pair.Key) ? SuggestionHint.FirstName : SuggestionHint.Plain))];

    private async Task<Result<Term, ClassificationError>> WriteAsync(string word, CategoryId categoryId, Func<Option<Term>, Term, Option<Term>> decide, CancellationToken cancellationToken)
    {
        if (ClassificationText.NormaliseTerm(word) is not Option<string>.Some text) return new Fail<Term, ClassificationError>(new InvalidTermText(word));

        var candidate = new Term(new TermId(Guid.NewGuid()), text.Value, categoryId, TermSource.Suggested, TermStatus.Active);
        await writeGate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            return await SaveAsync(candidate, decide, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            writeGate.Release();
        }
    }

    private Task<Result<Term, ClassificationError>> SaveAsync(Term candidate, Func<Option<Term>, Term, Option<Term>> decide, CancellationToken cancellationToken)
        => terms.ListAsync(cancellationToken).MapErrorAsync(_ => Unreadable("terms"))
            .BindAsync(all => DecidedAsync(Option.FromNullable(all.FirstOrDefault(term => term.CategoryId == candidate.CategoryId && term.Text == candidate.Text)), candidate, decide, cancellationToken));

    private Task<Result<Term, ClassificationError>> DecidedAsync(Option<Term> existing, Term candidate, Func<Option<Term>, Term, Option<Term>> decide, CancellationToken cancellationToken)
        => decide(existing, candidate).Match(
            changed => StoreAsync(existing, changed, cancellationToken),
            () => Task.FromResult<Result<Term, ClassificationError>>(new Ok<Term, ClassificationError>(existing.GetValueOrDefault(candidate))));

    private async Task<Result<Term, ClassificationError>> StoreAsync(Option<Term> existing, Term changed, CancellationToken cancellationToken)
    {
        var written = await existing.Match(_ => terms.UpdateAsync(changed, cancellationToken), () => terms.AddAsync(changed, cancellationToken)).ConfigureAwait(false);
        vocabulary.Invalidate();

        return written.Map(_ => changed);
    }
}
