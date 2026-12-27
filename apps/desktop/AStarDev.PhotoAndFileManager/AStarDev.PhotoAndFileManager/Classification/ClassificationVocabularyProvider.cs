using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification.Engine;

namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>Keeps the vocabulary built from the stored terms until a category or term changes, because building it from tens of thousands of terms takes time.</summary>
/// <param name="store">Holds the categories and terms.</param>
internal sealed class ClassificationVocabularyProvider(ClassificationStore store) : IDisposable
{
    private readonly SemaphoreSlim gate = new(1, 1);
    private (long Generation, ClassificationVocabulary Vocabulary)? kept;

    /// <summary>The vocabulary of every active term.</summary>
    /// <returns>The vocabulary; or why it could not be loaded, in which case the next call tries again.</returns>
    public async Task<Result<ClassificationVocabulary, ClassificationError>> GetAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            // Read first: a change during the load leaves the vocabulary marked as older than the store, so the next call loads it again.
            var generation = store.Generation;
            if (kept is { } current && current.Generation == generation) return current.Vocabulary;
            if (await store.CategoriesAsync(cancellationToken) is not Ok<IReadOnlyList<Category>, ClassificationError> categories) return new ClassificationError(ClassificationFailure.Storage);
            if (await store.TermsAsync(cancellationToken) is not Ok<IReadOnlyList<Term>, ClassificationError> terms) return new ClassificationError(ClassificationFailure.Storage);

            var vocabulary = ClassificationVocabulary.Create(categories.Value, terms.Value);
            kept = (generation, vocabulary);

            return vocabulary;
        }
        finally
        {
            _ = gate.Release();
        }
    }

    /// <inheritdoc/>
    public void Dispose() => gate.Dispose();
}
