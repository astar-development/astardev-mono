using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Seam over MSAL's silent token acquisition. MSAL's exceptions are captured and mapped inside, so the caller gets a <see cref="Result{TResult,TError}"/>.</summary>
internal interface ISilentSignIn
{
    /// <summary>Gets a fresh access token for one account from <paramref name="cache"/>, without any user interaction.</summary>
    /// <param name="cache">The token cache as it was last saved.</param>
    /// <param name="accountIdentifier">The provider's id for the account to sign in.</param>
    /// <param name="cancellationToken">Cancelling abandons the request.</param>
    /// <returns>The account, the token cache as MSAL left it, and the new access token; or <see cref="AuthenticationFailed"/> when the account is not in the cache or the user must sign in again, <see cref="Transient"/> when the provider cannot be reached. Cancellation propagates as
    /// <see cref="OperationCanceledException"/>.</returns>
    Task<Result<SignInOutcome, ProviderError>> AcquireAsync(byte[] cache, string accountIdentifier, CancellationToken cancellationToken);
}
