namespace AStarDev.CloudSync.IPC;

/// <summary>The categories, answering <see cref="GetSearchCategories"/>.</summary>
/// <param name="Categories">Every category, in name order.</param>
public sealed record SearchCategoriesView(IReadOnlyList<ClassificationCategoryView> Categories);
