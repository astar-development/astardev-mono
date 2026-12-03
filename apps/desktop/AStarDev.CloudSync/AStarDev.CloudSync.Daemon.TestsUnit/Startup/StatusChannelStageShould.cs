using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.Daemon.TestsUnit.Startup;

public sealed class StatusChannelStageShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static StatusChannelStage Create(FakeIpcServer server) => new(server, new StartupProgress(server, TimeProvider.System, NullLogger<StartupProgress>.Instance), NullLogger<StatusChannelStage>.Instance);

    [Fact]
    public async Task start_the_server_answering_only_the_daemon_status()
    {
        var ran = new List<string>();
        var server = new FakeIpcServer(ran);

        var result = await Create(server).ExecuteAsync(Token);
        var status = (await server.QueryAsync<GetDaemonStatus, DaemonStatusView>(new GetDaemonStatus(), Token)).ShouldBeOfType<Ok<DaemonStatusView, IpcError>>().Value;

        result.ShouldBeOfType<Ok<Unit, StartupError>>();
        ran.ShouldBe(["ipc"]);
        (status.State, status.Step).ShouldBe((DaemonState.Starting, StartupStep.StartingServices));
        server.Answers<GetSettings>().ShouldBeFalse();
    }

    [Fact]
    public async Task return_a_startup_error_named_after_the_stage_when_the_server_cannot_listen()
    {
        var result = await Create(new FakeIpcServer([], new ListenFailed("address in use"))).ExecuteAsync(Token);

        var error = result.ShouldBeOfType<Fail<Unit, StartupError>>().Error;
        error.StageName.ShouldBe("Open status channel");
        error.Cause.ShouldContain("address in use");
    }

    [Fact]
    public async Task return_a_startup_error_for_every_kind_of_ipc_failure()
    {
        IpcError[] failures =
        [
            new ConnectionFailed("a"), new NotConnected(), new ConnectionLost("b"), new FrameTooLarge(2, 1), new MalformedFrame("c"), new HandlerFailed("d"), new ListenFailed("e")
        ];

        foreach (var failure in failures)
        {
            var result = await Create(new FakeIpcServer([], failure)).ExecuteAsync(Token);

            result.ShouldBeOfType<Fail<Unit, StartupError>>().Error.Cause.ShouldNotBeNullOrWhiteSpace();
        }
    }

    [Fact]
    public async Task honour_cancellation()
    {
        using var source = new CancellationTokenSource();
        await source.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => Create(new FakeIpcServer([])).ExecuteAsync(source.Token));
    }
}
