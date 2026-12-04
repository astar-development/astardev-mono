namespace AStarDev.CloudSync.Ports;

/// <summary>One page of a file search.</summary>
/// <param name="Total">How many files match in all.</param>
/// <param name="Files">The files of this page, in the chosen order.</param>
public sealed record FileSearchPage(int Total, IReadOnlyList<FoundFile> Files);
