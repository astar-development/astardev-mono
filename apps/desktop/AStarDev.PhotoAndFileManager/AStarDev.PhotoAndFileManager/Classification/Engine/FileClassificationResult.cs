
namespace AStarDev.PhotoAndFileManager.Classification.Engine;

/// <summary>The candidates found for one file. No candidates means the file is unclassified.</summary>
/// <param name="Path">The classified path.</param>
/// <param name="Candidates">The candidates, one per term text and category.</param>
internal sealed record FileClassificationResult(string Path, IReadOnlyList<ClassificationCandidate> Candidates);
