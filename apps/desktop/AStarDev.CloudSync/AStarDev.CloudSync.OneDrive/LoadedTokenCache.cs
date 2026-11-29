namespace AStarDev.CloudSync.OneDrive;

/// <summary>A token cache read from the keyring. An empty <see cref="Cache"/> means nothing was stored yet.</summary>
/// <param name="Cache">The serialised MSAL token cache.</param>
internal sealed record StoredTokenCache(byte[] Cache);

/// <summary>The keyring holds a token cache that cannot be decoded, such as one left incomplete by a failed save. Only a fresh interactive sign-in recovers from it, by clearing it first.</summary>
/// <param name="Reason">Why the stored text could not be decoded, suitable for logs.</param>
internal sealed record CorruptTokenCache(string Reason);

/// <summary>What <see cref="ITokenCacheStore.LoadAsync"/> found in a keyring it could read.</summary>
internal union LoadedTokenCache(StoredTokenCache, CorruptTokenCache);
