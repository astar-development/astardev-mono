namespace AStarDev.CloudSync.IPC;

/// <summary>What one import changed, answering <see cref="GetClassificationImportSummary"/>.</summary>
/// <param name="CategoriesAdded">How many categories were created.</param>
/// <param name="TermsChanged">How many terms were added, or took the file's source or status.</param>
public sealed record ClassificationImportSummaryView(int CategoriesAdded, int TermsChanged);
