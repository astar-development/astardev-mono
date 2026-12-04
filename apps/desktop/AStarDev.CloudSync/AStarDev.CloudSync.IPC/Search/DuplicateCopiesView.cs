namespace AStarDev.CloudSync.IPC;

/// <summary>One page of the copies of a duplicate group, answering <see cref="GetDuplicateCopies"/>.</summary>
/// <param name="Total">How many copies the group holds; zero when the group is gone.</param>
/// <param name="Copies">The copies of this page, in path order.</param>
public sealed record DuplicateCopiesView(int Total, IReadOnlyList<DuplicateCopyView> Copies);
