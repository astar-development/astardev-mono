using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.OneDrive.TestsUnit;

public sealed class OneDriveSettingsShould
{
    [Fact]
    public void allow_a_transfer_sixty_seconds_with_no_bytes_moved_by_default()
        => new OneDriveSettings().StallTimeout.ShouldBe(TimeSpan.FromSeconds(60));

    [Theory]
    [InlineData("00:00:00")]
    [InlineData("-00:00:00.001")]
    [InlineData("-00:00:05")]
    [InlineData("50.00:00:00")]
    public void reject_a_stall_timeout_that_is_not_positive_or_is_longer_than_a_timer_can_wait(string stallTimeout)
    {
        using var host = OneDriveTestHost.Create(stallTimeout);

        var failure = Should.Throw<OptionsValidationException>(() => host.Services.GetRequiredService<IOptions<OneDriveSettings>>().Value);

        failure.Failures.ShouldHaveSingleItem().ShouldContain(nameof(OneDriveSettings.StallTimeout));
    }

    [Fact]
    public async Task stop_the_host_from_starting_with_a_stall_timeout_of_zero()
    {
        using var host = OneDriveTestHost.Create("00:00:00");

        await Should.ThrowAsync<OptionsValidationException>(() => host.StartAsync(TestContext.Current.CancellationToken));
    }

    [Theory]
    [InlineData("00:00:00.001")]
    [InlineData("00:00:05")]
    [InlineData("49.00:00:00")]
    public void accept_a_positive_stall_timeout_a_timer_can_wait(string stallTimeout)
    {
        using var host = OneDriveTestHost.Create(stallTimeout);

        host.Services.GetRequiredService<IOptions<OneDriveSettings>>().Value.StallTimeout.ShouldBe(TimeSpan.Parse(stallTimeout, CultureInfo.InvariantCulture));
    }
}
