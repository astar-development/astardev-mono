using AStarDev.PhotoAndFileManager.Classification.Engine;
using AStarDev.PhotoAndFileManager.Classification;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Classification;

internal static class ClassificationTestData
{
    internal static readonly Guid Colour = Guid.NewGuid();

    internal static readonly Guid Place = Guid.NewGuid();

    internal static string PathOf(string value) => value;

    internal static Term Term(string text, Guid category) => Term(text, category, TermSource.Seed, TermStatus.Active);

    internal static Term Term(string text, Guid category, TermSource source, TermStatus status) => new(Guid.NewGuid(), text, category, source, status);

    internal static ClassificationVocabulary Vocabulary(params Term[] terms) => ClassificationVocabulary.Create([new Category(Colour, "Colour"), new Category(Place, "Place")], terms);

    internal static string[] Texts(IEnumerable<ClassificationCandidate> candidates) => [.. candidates.Select(candidate => candidate.Term.Text)];
}
