namespace AStarDev.CloudSync.IPC;

/// <summary>One page of user tags, answering <see cref="ListUserFileTags"/>.</summary>
/// <param name="Tags">The tags.</param>
/// <param name="HasMore">Whether more tags follow the last one.</param>
/// <param name="Total">How many user tags there are in all; only on the first page, because counting reads them all.</param>
public sealed record UserFileTagsView(IReadOnlyList<UserFileTagView> Tags, bool HasMore, long? Total);
