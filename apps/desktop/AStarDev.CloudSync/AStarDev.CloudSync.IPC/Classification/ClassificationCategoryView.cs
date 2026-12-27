namespace AStarDev.CloudSync.IPC;

/// <summary>One category of terms.</summary>
/// <param name="Id">The category's identity.</param>
/// <param name="Name">Its name.</param>
public sealed record ClassificationCategoryView(Guid Id, string Name);
