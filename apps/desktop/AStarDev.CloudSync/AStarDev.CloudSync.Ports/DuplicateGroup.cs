namespace AStarDev.CloudSync.Ports;

/// <summary>Byte-identical files of one account.</summary>
/// <param name="Key">What the copies share.</param>
/// <param name="AccountName">The display name of the account.</param>
/// <param name="Copies">The first page of the copies, in path order; its total is how many copies the group holds.</param>
public sealed record DuplicateGroup(DuplicateGroupKey Key, string AccountName, Page<DuplicateCopy> Copies)
{
    /// <summary>The bytes that removing every copy but one would free.</summary>
    public long WastedBytes => Key.Size * (Copies.Total - 1);
}
