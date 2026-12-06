using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.Classification.Engine;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Classification;

/// <summary>Edits terms through the term store.</summary>
/// <param name="terms">Stores terms.</param>
internal sealed class ClassificationTermEditor(ITermStore terms) : IClassificationTermEditor
{
    /// <inheritdoc />
    public async Task<Result<Term, ClassificationError>> UpdateAsync(TermId id, string text, CategoryId categoryId, bool ignored, CancellationToken cancellationToken)
        => await ClassificationText.NormaliseTerm(text).Match(
            normalised => terms.ListAsync(cancellationToken).MapErrorAsync(_ => Unreadable())
                .BindAsync(all => Task.FromResult(Edited(all, id, normalised, categoryId, ignored)))
                .BindAsync(async Task<Result<Term, ClassificationError>> (edited) => (await terms.UpdateAsync(edited, cancellationToken).ConfigureAwait(false)).Map(_ => edited)),
            () => Task.FromResult<Result<Term, ClassificationError>>(new Fail<Term, ClassificationError>(new InvalidTermText(text)))).ConfigureAwait(false);

    private static Result<Term, ClassificationError> Edited(IReadOnlyList<Term> all, TermId id, string normalised, CategoryId categoryId, bool ignored)
        => Option.FromNullable(all.FirstOrDefault(term => term.Id == id)).Match(
            Result<Term, ClassificationError> (existing) => new Ok<Term, ClassificationError>(existing with
            {
                Text = normalised,
                CategoryId = categoryId,
                Status = ignored ? TermStatus.Ignored : TermStatus.Active,
                Source = existing.Text == normalised && existing.CategoryId == categoryId ? existing.Source : TermSource.User
            }),
            () => new Fail<Term, ClassificationError>(new TermNotFound(id)));

    private static ClassificationError Unreadable() => new StorageFailed("The terms could not be read");
}
