namespace AStarDev.CloudSync.IPC;

/// <summary>The terms CloudSync still holds, answering <see cref="GetClassificationTerms"/>.</summary>
/// <param name="Categories">Every category, in every reply.</param>
/// <param name="Terms">The page of terms, ignored ones included.</param>
/// <param name="Total">How many terms there are in all.</param>
public sealed record ClassificationTermsView(IReadOnlyList<ClassificationCategoryView> Categories, IReadOnlyList<ClassificationTermView> Terms, int Total);
