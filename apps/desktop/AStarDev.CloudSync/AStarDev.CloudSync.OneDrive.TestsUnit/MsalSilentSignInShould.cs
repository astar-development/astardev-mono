using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.OneDrive.TestsUnit;

public sealed class MsalSilentSignInShould
{
    [Fact]
    public async Task ask_for_a_fresh_sign_in_naming_the_help_link_when_the_account_is_unknown()
    {
        var signIn = new MsalSilentSignIn(new OneDriveOptions("client", OneDriveOptions.ConsumersAuthority));

        var result = await signIn.AcquireAsync([], "unknown", TestContext.Current.CancellationToken);

        result.ShouldBeOfType<Fail<SignInOutcome, ProviderError>>().Error.Value.ShouldBeOfType<AuthenticationFailed>().Message.ShouldContain(ErrorLinks.Root + "CS-ONEDRIVE-0001");
    }
}
