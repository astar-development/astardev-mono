namespace AStarDev.CloudSync.OneDrive.TestsUnit;

public sealed class OneDriveSettingsShould
{
    [Fact]
    public void allow_a_transfer_sixty_seconds_with_no_bytes_moved_by_default()
        => new OneDriveSettings().StallTimeout.ShouldBe(TimeSpan.FromSeconds(60));
}
