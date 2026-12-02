using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>Signs in to OneDrive, keeps the token cache in the <see cref="ITokenCacheStore"/> and hands the access token to the account's holder in <see cref="OneDriveAccounts"/>.</summary>
internal sealed class OneDriveConnector(ITokenCacheStore store, OneDriveAccounts accounts, IBrowserSignIn signIn)
{
    /// <summary>Loads the stored token cache, runs the browser sign-in with it, and saves the updated cache before returning the account.</summary>
    /// <returns>The signed-in account, or a <see cref="ProviderError"/> when the keyring cannot be read or written or sign-in fails. A corrupt stored cache is cleared and the sign-in starts from an empty one. Nothing is saved and no token is kept after a failed sign-in.</returns>
    public async Task<Result<ProviderAccount, ProviderError>> ConnectAsync(CancellationToken cancellationToken)
        => await store.LoadAsync(cancellationToken)
            .BindAsync(loaded => UsableAsync(loaded, cancellationToken))
            .BindAsync(cache => SignInAndSaveAsync(cache, cancellationToken))
            .ConfigureAwait(false);

    private Task<Result<byte[], ProviderError>> UsableAsync(LoadedTokenCache loaded, CancellationToken cancellationToken) => loaded switch
    {
        StoredTokenCache stored => Task.FromResult<Result<byte[], ProviderError>>(new Ok<byte[], ProviderError>(stored.Cache)),
        CorruptTokenCache => ClearedAsync(cancellationToken),
        _ => throw new InvalidOperationException("Unexpected token cache type.")
    };

    private async Task<Result<byte[], ProviderError>> ClearedAsync(CancellationToken cancellationToken)
        => (await store.ClearAsync(cancellationToken).ConfigureAwait(false)).Map(_ => Array.Empty<byte>());

    private async Task<Result<ProviderAccount, ProviderError>> SignInAndSaveAsync(byte[] cache, CancellationToken cancellationToken)
    {
        var outcome = await Try.RunAsync(token => signIn.SignInAsync(cache, token), cancellationToken).ConfigureAwait(false);

        return outcome.ToResult(AuthenticationErrors.From) switch
        {
            Ok<SignInOutcome, ProviderError> ok => await SaveAsync(ok.Value, cancellationToken).ConfigureAwait(false),
            Fail<SignInOutcome, ProviderError> fail => new Fail<ProviderAccount, ProviderError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private async Task<Result<ProviderAccount, ProviderError>> SaveAsync(SignInOutcome outcome, CancellationToken cancellationToken)
    {
        var saved = await store.SaveAsync(outcome.Cache, cancellationToken).ConfigureAwait(false);

        return saved switch
        {
            Ok<Unit, ProviderError> => Authorised(outcome),
            Fail<Unit, ProviderError> fail => new Fail<ProviderAccount, ProviderError>(fail.Error),
            _ => throw new InvalidOperationException("Unexpected result type.")
        };
    }

    private Ok<ProviderAccount, ProviderError> Authorised(SignInOutcome outcome)
    {
        accounts.Set(outcome.Account.AccountIdentifier, outcome.AccessToken, outcome.ExpiresOn);

        return new Ok<ProviderAccount, ProviderError>(outcome.Account);
    }
}
