namespace AStarDev.CloudSync.IPC;

/// <summary>One category a file search can filter by, with its terms.</summary>
/// <param name="Id">The category's identity, as in <see cref="ClassificationCategoryView.Id"/>.</param>
/// <param name="Name">The name shown to the user.</param>
/// <param name="Terms">The category's active terms linked to at least one file, in text order.</param>
public sealed record SearchCategoryView(Guid Id, string Name, IReadOnlyList<SearchTermView> Terms);
