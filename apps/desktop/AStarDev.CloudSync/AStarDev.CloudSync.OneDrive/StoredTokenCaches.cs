using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Reads a <see cref="LoadedTokenCache"/> for the callers that cannot recover from a corrupt one, because only an interactive sign-in may clear it.</summary>
internal static class StoredTokenCaches
{
    /// <summary>The stored cache bytes, or <see cref="AuthenticationFailed"/> asking for a fresh sign-in when the stored cache is corrupt, so the account shows it must sign in again.</summary>
    /// <param name="loaded">What the store found.</param>
    public static Result<byte[], ProviderError> Required(LoadedTokenCache loaded) => loaded switch
    {
        StoredTokenCache stored => new Ok<byte[], ProviderError>(stored.Cache),
        CorruptTokenCache corrupt => new Fail<byte[], ProviderError>(new AuthenticationFailed($"The stored OneDrive sign-in is corrupt, so sign in again. {corrupt.Reason}")),
        _ => throw new InvalidOperationException("Unexpected token cache type.")
    };
}
