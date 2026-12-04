namespace AStarDev.CloudSync.Ports;

/// <summary>What <see cref="IDuplicateStore.ListGroupsAsync"/> reads.</summary>
/// <param name="Skip">How many groups to skip, most wasted space first.</param>
/// <param name="Take">The most groups to return.</param>
/// <param name="CopyTake">The most copies each group carries; the rest are read with <see cref="IDuplicateStore.ListCopiesAsync"/>.</param>
public sealed record DuplicateCriteria(int Skip, int Take, int CopyTake);
