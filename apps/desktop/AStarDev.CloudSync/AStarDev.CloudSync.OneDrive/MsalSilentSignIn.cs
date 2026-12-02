using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Identity.Client;

namespace AStarDev.CloudSync.OneDrive;

/// <summary>MSAL public client acquiring tokens silently from the saved cache.</summary>
internal sealed class MsalSilentSignIn(OneDriveOptions options) : ISilentSignIn
{
    private const string AccountMissingMessage = "The account is not in the stored sign-in, so the user must sign in again.";

    private static readonly string[] scopes = ["Files.ReadWrite", "offline_access"];

    /// <inheritdoc/>
    /// <remarks>An account that is not in the cache is <see cref="AuthenticationFailed"/> naming the help link, the same failure as a refresh token MSAL no longer accepts.</remarks>
    public Task<Result<SignInOutcome, ProviderError>> AcquireAsync(byte[] cache, string accountIdentifier, CancellationToken cancellationToken)
        => Try.Run(() => MsalApplication.Create(options, cache)).ToResult(AuthenticationErrors.From)
            .BindAsync(application => Try.RunAsync(_ => application.Client.GetAccountAsync(accountIdentifier), cancellationToken).ToResultAsync(AuthenticationErrors.From)
                .BindAsync(found => Option.FromNullable(found).Match(account => AcquireTokenAsync(application, account, cancellationToken), () => Task.FromResult(AccountMissing()))));

    private static async Task<Result<SignInOutcome, ProviderError>> AcquireTokenAsync(MsalApplication application, IAccount account, CancellationToken cancellationToken)
        => (await Try.RunAsync(token => application.Client.AcquireTokenSilent(scopes, account).ExecuteAsync(token), cancellationToken).ToResultAsync(AuthenticationErrors.From).ConfigureAwait(false))
            .Map(result => new SignInOutcome(new ProviderAccount(result.Account.HomeAccountId.Identifier, result.Account.Username), application.Cache, result.AccessToken, result.ExpiresOn));

    private static Result<SignInOutcome, ProviderError> AccountMissing()
        => new Fail<SignInOutcome, ProviderError>(new AuthenticationFailed($"{AccountMissingMessage} See {ErrorLinks.For(OneDriveErrorCodes.AccountNotSignedIn)}"));
}
