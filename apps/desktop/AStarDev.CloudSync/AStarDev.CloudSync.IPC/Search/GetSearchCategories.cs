namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for the categories and terms a file search can filter by: the active terms linked to at least one file, each with its file count, and the categories that hold such a term.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the categories, terms or links cannot be read.
/// </summary>
/// <example>
/// <code>
/// var view = await client.QueryAsync(new GetSearchCategories(), cancellationToken);
/// </code>
/// </example>
public sealed record GetSearchCategories : IQuery<SearchCategoriesView>;
