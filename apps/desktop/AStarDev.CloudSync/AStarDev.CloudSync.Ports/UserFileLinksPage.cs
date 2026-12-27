using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Ports;

/// <summary>One page of user links, answering <see cref="IFileClassificationStore.ListUserLinksAsync"/>.</summary>
/// <param name="Links">The links, in the store's item then term id order.</param>
/// <param name="HasMore">Whether more links follow the last one.</param>
/// <param name="Total">How many user links there are on every page together; none except on the first page, because counting reads them all.</param>
public sealed record UserFileLinksPage(IReadOnlyList<UserFileLink> Links, bool HasMore, Option<long> Total);
