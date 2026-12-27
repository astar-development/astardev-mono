namespace AStarDev.CloudSync.IPC;

/// <summary>One page of user tags, answering <see cref="ListUserFileTags"/>.</summary>
/// <param name="Tags">The tags, in item then term id order.</param>
/// <param name="HasMore">Whether more tags follow the last one.</param>
/// <param name="Total">How many user tags there are on every page together; only on the first page, because counting reads them all, and <see langword="null"/> on the others.</param>
public sealed record UserFileTagsView(IReadOnlyList<UserFileTagView> Tags, bool HasMore, long? Total);
