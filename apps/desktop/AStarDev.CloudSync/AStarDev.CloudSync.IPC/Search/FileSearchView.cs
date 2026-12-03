namespace AStarDev.CloudSync.IPC;

/// <summary>One page of matching files, answering <see cref="SearchFiles"/>.</summary>
/// <param name="Total">How many files match in all.</param>
/// <param name="Files">The files of this page, in the chosen order.</param>
public sealed record FileSearchView(int Total, IReadOnlyList<FileSearchResultView> Files);
