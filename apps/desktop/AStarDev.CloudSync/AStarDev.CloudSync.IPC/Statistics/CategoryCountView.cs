namespace AStarDev.CloudSync.IPC;

/// <summary>How many files one classification category holds.</summary>
/// <param name="Name">The category's name.</param>
/// <param name="FileCount">How many files have at least one active term in the category.</param>
public sealed record CategoryCountView(string Name, long FileCount);
