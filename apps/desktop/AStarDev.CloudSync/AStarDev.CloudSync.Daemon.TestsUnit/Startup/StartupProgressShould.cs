using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Startup;

public sealed class StartupProgressShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StartupProgress Create(FakeIpcServer server) => new(server, TimeProvider.System, NullLogger<StartupProgress>.Instance);

    [Fact]
    public void start_on_starting_services()
    {
        var status = Create(new FakeIpcServer([])).Current;

        (status.State, status.Step).ShouldBe((DaemonState.Starting, StartupStep.StartingServices));
    }

    [Fact]
    public async Task publish_each_step_with_its_detail()
    {
        var server = new FakeIpcServer([]);
        var progress = Create(server);

        await progress.ReportAsync(StartupStep.SigningIn, "me@example.com", Token);
        await progress.ReportAsync(StartupStep.RecoveringOperations, Token);

        server.Published.OfType<DaemonStatusChanged>().Select(changed => (changed.Status.Step, changed.Status.Detail)).ShouldBe([(StartupStep.SigningIn, "me@example.com"), (StartupStep.RecoveringOperations, null)]);
        progress.Current.Step.ShouldBe(StartupStep.RecoveringOperations);
    }

    [Fact]
    public async Task report_running_and_ready_once_startup_has_finished()
    {
        var progress = Create(new FakeIpcServer([]));
        await progress.ReportAsync(StartupStep.ResumingSync, "Documents", Token);

        await progress.ReadyAsync(Token);

        (progress.Current.State, progress.Current.Step, progress.Current.Detail).ShouldBe((DaemonState.Running, StartupStep.Ready, (string?)null));
    }

    [Fact]
    public async Task honour_cancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => Create(new FakeIpcServer([])).ReportAsync(StartupStep.LoadingAccounts, source.Token));
    }
}
