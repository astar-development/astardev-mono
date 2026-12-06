namespace AStarDev.CloudSync.IPC;

/// <summary>The categories and terms to filter by, answering <see cref="GetSearchCategories"/>.</summary>
/// <param name="Categories">Every category holding an active term linked to at least one file, in name order.</param>
public sealed record SearchCategoriesView(IReadOnlyList<SearchCategoryView> Categories);
