namespace AStarDev.CloudSync.Classification;

/// <summary>A tag another program attaches to a file: a term text in a named category.</summary>
/// <param name="Text">The term text, normalised like any term text before it is matched.</param>
/// <param name="CategoryName">The category name, trimmed and matched ignoring case.</param>
public sealed record ExternalTag(string Text, string CategoryName);
