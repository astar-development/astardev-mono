using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Signs a stored OneDrive account in again from the token cache, with no browser.</summary>
internal sealed class OneDriveReconnector(ITokenCacheStore store, OneDriveAccounts accounts, ISilentSignIn signIn)
{
    /// <summary>Loads the stored cache, acquires a token silently and saves the cache MSAL refreshed.</summary>
    /// <returns>The account, or a <see cref="ProviderError"/>. Nothing is saved and no token is kept after a failure.</returns>
    public async Task<Result<ProviderAccount, ProviderError>> ReconnectAsync(string accountIdentifier, CancellationToken cancellationToken)
        => await store.LoadAsync(cancellationToken)
            .BindAsync(loaded => Task.FromResult(StoredTokenCaches.Required(loaded)))
            .BindAsync(cache => AcquireAsync(cache, accountIdentifier, cancellationToken))
            .ConfigureAwait(false);

    private Task<Result<ProviderAccount, ProviderError>> AcquireAsync(byte[] cache, string accountIdentifier, CancellationToken cancellationToken)
        => signIn.AcquireAsync(cache, accountIdentifier, cancellationToken).BindAsync(outcome => SaveAsync(outcome, cancellationToken));

    private async Task<Result<ProviderAccount, ProviderError>> SaveAsync(SignInOutcome outcome, CancellationToken cancellationToken)
        => await store.SaveAsync(outcome.Cache, cancellationToken).ConfigureAwait(false) switch
        {
            Ok<Unit, ProviderError> => Authorised(outcome),
            Fail<Unit, ProviderError> fail => new Fail<ProviderAccount, ProviderError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };

    private Ok<ProviderAccount, ProviderError> Authorised(SignInOutcome outcome)
    {
        accounts.Set(outcome.Account.AccountIdentifier, outcome.AccessToken, outcome.ExpiresOn);

        return new Ok<ProviderAccount, ProviderError>(outcome.Account);
    }
}
