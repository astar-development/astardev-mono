using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.Localisation;
using Microsoft.Extensions.Time.Testing;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Daemon;

public sealed class DaemonLinkViewModelShould
{
    private static readonly LocalisationService English = LocalisationService.Load(typeof(LocalisationService).Assembly, LocalisationService.DefaultLanguage);

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public void start_out_connecting()
    {
        var link = Link(new FakeDaemon());

        link.State.ShouldBe(DaemonLinkState.Connecting);
        link.StatusText.ShouldBe(English.Get(PhotoManagerText.Connecting));
    }

    [Fact]
    public async Task show_connected_when_the_daemon_is_running()
    {
        var link = Link(new FakeDaemon());

        await link.CheckAsync(Token);

        link.State.ShouldBe(DaemonLinkState.Connected);
        link.StatusText.ShouldBe(English.Get(PhotoManagerText.Connected));
    }

    [Fact]
    public async Task show_unavailable_when_the_daemon_is_not_running()
    {
        var link = Link(new FakeDaemon { Reachable = false });

        await link.CheckAsync(Token);

        link.State.ShouldBe(DaemonLinkState.Unavailable);
        link.StatusText.ShouldBe(English.Get(PhotoManagerText.Unavailable));
    }

    [Fact]
    public async Task show_unavailable_while_the_daemon_is_still_starting()
    {
        var link = Link(new FakeDaemon { State = DaemonState.Starting });

        await link.CheckAsync(Token);

        link.State.ShouldBe(DaemonLinkState.Unavailable);
    }

    [Fact]
    public async Task close_every_connection_it_opens()
    {
        var daemon = new FakeDaemon();
        var unreachable = new FakeDaemon { Reachable = false };

        await Link(daemon).CheckAsync(Token);
        await Link(unreachable).CheckAsync(Token);

        daemon.Disposals.ShouldBe(1);
        unreachable.Disposals.ShouldBe(1);
    }

    [Fact]
    public async Task check_again_every_interval_until_cancelled()
    {
        var daemon = new FakeDaemon { Reachable = false };
        var time = new FakeTimeProvider();
        var link = Link(daemon, time);
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(Token);

        var running = link.RunAsync(stop.Token);
        await WaitForAsync(() => link.State == DaemonLinkState.Unavailable);
        daemon.Reachable = true;
        time.Advance(DaemonLinkViewModel.Interval);
        await WaitForAsync(() => link.State == DaemonLinkState.Connected);
        await stop.CancelAsync();

        await running;
        link.State.ShouldBe(DaemonLinkState.Connected);
    }

    private static DaemonLinkViewModel Link(FakeDaemon daemon, TimeProvider? time = null) => new(() => daemon, English, time ?? TimeProvider.System, action => action());

    private static async Task WaitForAsync(Func<bool> condition)
    {
        for (var attempt = 0; attempt < 200 && !condition(); attempt++) await Task.Delay(10, Token);

        condition().ShouldBeTrue();
    }
}
