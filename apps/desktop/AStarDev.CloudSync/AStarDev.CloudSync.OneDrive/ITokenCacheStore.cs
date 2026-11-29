using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Where the serialised MSAL token cache is kept between runs. An empty array means nothing is stored yet.</summary>
internal interface ITokenCacheStore
{
    /// <summary>Returns the stored cache, an empty one when nothing is stored yet, or <see cref="CorruptTokenCache"/> when what is stored cannot be decoded. A store that cannot be reached is a failure, never an empty cache.</summary>
    Task<Result<LoadedTokenCache, ProviderError>> LoadAsync(CancellationToken cancellationToken);

    /// <summary>Replaces whatever is stored with <paramref name="cache"/>.</summary>
    Task<Result<Unit, ProviderError>> SaveAsync(byte[] cache, CancellationToken cancellationToken);

    /// <summary>Removes the stored cache. Succeeds when nothing was stored; a store that cannot be reached is a failure, because the sign-in might still be there.</summary>
    Task<Result<Unit, ProviderError>> ClearAsync(CancellationToken cancellationToken);
}
