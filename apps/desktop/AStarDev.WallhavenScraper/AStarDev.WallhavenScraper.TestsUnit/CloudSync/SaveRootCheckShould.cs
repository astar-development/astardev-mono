using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.WallhavenScraper.CloudSync;

namespace AStarDev.WallhavenScraper.TestsUnit.CloudSync;

public sealed class SaveRootCheckShould
{
    private readonly FakeDaemon daemon = new();

    [Fact]
    public async Task WarnWhenOutsideEverySyncScope()
    {
        var job = new SyncJobView(Guid.NewGuid(), Guid.NewGuid(), "Personal", "/home/test/OneDrive", SyncBootstrapMode.Merge);
        daemon.Jobs.Add(job);
        daemon.Scopes[job.Id] = [new SyncScopeView("pictures") { Path = "Pictures" }, new SyncScopeView("private") { Path = "Pictures/Private", IsExcluded = true }];

        var outside = await new SaveRootCheck(() => daemon).CheckAsync(["/home/test/OneDrive/Pictures/Wallpapers", "/home/test/OneDrive/Pictures/Private/Famous", "/home/test/Elsewhere"], TestContext.Current.CancellationToken);

        outside.ShouldBeOfType<Ok<IReadOnlyList<string>, IpcError>>().Value.ShouldBe(["/home/test/OneDrive/Pictures/Private/Famous", "/home/test/Elsewhere"]);
    }

    [Fact]
    public async Task ReportThatTheCheckCouldNotBeMadeWhenTheDaemonIsDown()
    {
        daemon.Reachable = false;

        var outside = await new SaveRootCheck(() => daemon).CheckAsync(["/home/test/Elsewhere"], TestContext.Current.CancellationToken);

        _ = outside.ShouldBeOfType<Fail<IReadOnlyList<string>, IpcError>>();
    }
}
