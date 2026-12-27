namespace AStarDev.PhotoAndFileManager.Classification;

/// <summary>What an import changed. Both are zero when everything in the file was already stored.</summary>
/// <param name="CategoriesAdded">How many categories were created.</param>
/// <param name="TermsChanged">How many terms were added, or took the file's source or status.</param>
internal sealed record ClassificationImportSummary(int CategoriesAdded, int TermsChanged);
