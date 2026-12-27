
namespace AStarDev.PhotoAndFileManager.Classification.Engine;

/// <summary>Matches the words in the file name, without its extension, against vocabulary terms.</summary>
internal sealed class DictionaryTermSignal : IClassificationSignal
{
    /// <inheritdoc />
    public IReadOnlyList<ClassificationCandidate> Evaluate(string path, ClassificationVocabulary vocabulary)
    {
        var matches = new List<Term>();
        PhraseMatcher.MatchInto(matches, ClassificationTokeniser.Tokenise(Path.GetFileNameWithoutExtension(path.AsSpan())), vocabulary.PhraseIndex);

        return SignalCandidates.Create(matches, vocabulary, SignalKind.Vocabulary);
    }
}
