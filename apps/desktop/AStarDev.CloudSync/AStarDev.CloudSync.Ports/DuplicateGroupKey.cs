using AStarDev.CloudSync.Domain;

namespace AStarDev.CloudSync.Ports;

/// <summary>What every copy of a duplicate group shares.</summary>
/// <param name="AccountId">The account that holds the copies.</param>
/// <param name="Size">The size in bytes of each copy.</param>
/// <param name="Hash">The local content hash of each copy.</param>
public sealed record DuplicateGroupKey(AccountId AccountId, long Size, string Hash);
