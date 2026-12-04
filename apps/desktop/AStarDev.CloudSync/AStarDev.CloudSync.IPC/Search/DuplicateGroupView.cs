namespace AStarDev.CloudSync.IPC;

/// <summary>Byte-identical files of one account.</summary>
/// <param name="AccountId">The account that holds the copies.</param>
/// <param name="AccountName">The display name of the account.</param>
/// <param name="Size">The size in bytes of each copy.</param>
/// <param name="Hash">The local content hash the copies share.</param>
/// <param name="CopyCount">How many copies the group holds; at least two.</param>
/// <param name="WastedBytes">The bytes that removing every copy but one would free.</param>
/// <param name="Copies">The first copies, in path order; read the rest with <see cref="GetDuplicateCopies"/>.</param>
public sealed record DuplicateGroupView(Guid AccountId, string AccountName, long Size, string Hash, int CopyCount, long WastedBytes, IReadOnlyList<DuplicateCopyView> Copies);
