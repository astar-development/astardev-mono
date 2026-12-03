using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.OneDrive.TestsUnit;

public sealed class OneDriveServiceCollectionExtensionsShould
{
    [Fact]
    public void give_every_account_transfer_the_configured_stall_timeout()
    {
        using var host = OneDriveTestHost.Create("00:00:07");
        var accounts = host.Services.GetRequiredService<OneDriveAccounts>();

        accounts.For("one").Transfer.StallTimeout.ShouldBe(TimeSpan.FromSeconds(7));
        accounts.For("two").Transfer.StallTimeout.ShouldBe(TimeSpan.FromSeconds(7));
    }

    [Fact]
    public void give_an_account_transfer_a_sixty_second_stall_timeout_when_none_is_configured()
    {
        using var host = OneDriveTestHost.Create();

        host.Services.GetRequiredService<OneDriveAccounts>().For("one").Transfer.StallTimeout.ShouldBe(TimeSpan.FromSeconds(60));
    }
}
