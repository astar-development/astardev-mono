using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IDuplicateStore.ListGroupsAsync"/> reads. The filters are combined with AND; a group matches when any of its copies matches, and then keeps every copy. The name comes from the user, so <see cref="ToString"/> is redacted.</summary>
/// <param name="Skip">How many groups to skip, most wasted space first.</param>
/// <param name="Take">The most groups to return.</param>
/// <param name="CopyTake">The most copies each group carries; the rest are read with <see cref="IDuplicateStore.ListCopiesAsync"/>.</param>
/// <param name="Name">A copy's file name must contain this, ignoring case. Empty matches every name.</param>
/// <param name="MinimumSize">The size in bytes of each copy must be at least this; <see langword="null"/> for no lower bound.</param>
/// <param name="CategoryIds">A copy must be in at least one of these categories. <see langword="null"/> or empty matches every file.</param>
public sealed record DuplicateCriteria(int Skip, int Take, int CopyTake, string Name = "", long? MinimumSize = null, IReadOnlyList<CategoryId>? CategoryIds = null)
{
    /// <summary>Returns a redacted form, because the name comes from the user.</summary>
    public override string ToString() => "DuplicateCriteria(redacted)";
}
