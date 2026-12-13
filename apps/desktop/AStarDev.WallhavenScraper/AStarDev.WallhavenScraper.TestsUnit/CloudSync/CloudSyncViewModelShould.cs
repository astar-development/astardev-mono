using AStarDev.CloudSync.IPC;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Localisation;

namespace AStarDev.WallhavenScraper.TestsUnit.CloudSync;

public sealed class CloudSyncViewModelShould
{
    private static readonly IpcError Starting = new ConnectionFailed(DaemonConnection.NotRunningReason(DaemonState.Starting));

    [Fact]
    public void SayCloudSyncIsStillStartingWhileTheDaemonStartsSoonAfterLaunch()
        => CloudSyncViewModel.UncheckedText(Starting, TimeSpan.FromMinutes(4)).ShouldBe(CloudSyncText.SaveRootsWaitingForCloudSync);

    [Fact]
    public void SayCloudSyncIsNotAvailableOnceItHasBeenStartingForTooLong()
        => CloudSyncViewModel.UncheckedText(Starting, CloudSyncViewModel.StartingGrace).ShouldBe(CloudSyncText.SaveRootsUnchecked);

    [Fact]
    public void SayCloudSyncIsNotAvailableWhenTheDaemonCannotBeReached()
        => CloudSyncViewModel.UncheckedText(new ConnectionFailed("No socket."), TimeSpan.Zero).ShouldBe(CloudSyncText.SaveRootsUnchecked);
}
