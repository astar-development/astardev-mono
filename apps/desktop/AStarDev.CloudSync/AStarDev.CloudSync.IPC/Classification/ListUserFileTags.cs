namespace AStarDev.CloudSync.IPC;

/// <summary>
/// Asks the daemon for one page of the terms the user or another program linked to files, so the photo manager can copy them once. Links classification made are left out, because it can make them again.
/// Only the files <see cref="ListImageFiles"/> can list are covered. Pages are read by item and term id, not by offset: pass the last tag of the previous page until <see cref="UserFileTagsView.HasMore"/> is <see langword="false"/>.
/// Fails with <see cref="HandlerFailed"/>, carrying a message fit for display, in recovery mode or when the tags cannot be read.
/// </summary>
/// <param name="After">Start after this tag; <see langword="null"/> starts at the first.</param>
/// <param name="Take">The most tags to return. At least one; the daemon returns at most 8,000, which fit one message.</param>
/// <example>
/// <code>
/// var page = await client.QueryAsync(new ListUserFileTags(lastTag), cancellationToken);
/// </code>
/// </example>
public sealed record ListUserFileTags(UserFileTagView? After = null, int Take = 8000) : IQuery<UserFileTagsView>;
