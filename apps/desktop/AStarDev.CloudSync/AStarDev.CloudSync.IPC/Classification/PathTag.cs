namespace AStarDev.CloudSync.IPC;

/// <summary>One tag to attach to a file.</summary>
/// <param name="Text">The term text; matched to a stored term ignoring case and extra spaces.</param>
/// <param name="Category">The category name; matched to a stored category ignoring case, or created as given.</param>
public sealed record PathTag(string Text, string Category);
