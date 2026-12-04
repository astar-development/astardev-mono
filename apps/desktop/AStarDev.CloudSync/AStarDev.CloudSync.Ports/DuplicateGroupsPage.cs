namespace AStarDev.CloudSync.Ports;

/// <summary>One page of duplicate groups.</summary>
/// <param name="Total">How many groups there are in all.</param>
/// <param name="WastedBytes">The bytes every group together wastes.</param>
/// <param name="UnhashedFiles">How many non-empty files on disk have no content hash yet, so are not checked.</param>
/// <param name="Groups">The groups of this page, most wasted space first.</param>
public sealed record DuplicateGroupsPage(int Total, long WastedBytes, int UnhashedFiles, IReadOnlyList<DuplicateGroup> Groups);
