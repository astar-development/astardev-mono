namespace AStarDev.CloudSync.IPC;

/// <summary>One page of duplicate groups, answering <see cref="GetDuplicateGroups"/>.</summary>
/// <param name="Total">How many groups there are in all.</param>
/// <param name="WastedBytes">The bytes every group together wastes: each group's size times its copies beyond the first.</param>
/// <param name="UnhashedFiles">How many non-empty files on disk have no content hash yet, so were not checked.</param>
/// <param name="Groups">The groups of this page, most wasted space first.</param>
public sealed record DuplicateGroupsView(int Total, long WastedBytes, int UnhashedFiles, IReadOnlyList<DuplicateGroupView> Groups);
