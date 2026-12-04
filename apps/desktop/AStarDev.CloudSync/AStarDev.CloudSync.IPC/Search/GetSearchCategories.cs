namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for the categories a file search can filter by, without reading the terms.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, when the categories cannot be read.
/// </summary>
/// <example>
/// <code>
/// var view = await client.QueryAsync(new GetSearchCategories(), cancellationToken);
/// </code>
/// </example>
public sealed record GetSearchCategories : IQuery<SearchCategoriesView>;
