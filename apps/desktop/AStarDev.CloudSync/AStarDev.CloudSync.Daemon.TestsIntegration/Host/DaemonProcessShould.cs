using System.Diagnostics;
using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Daemon.TestsIntegration.Host;

public sealed class DaemonProcessShould : IDisposable
{
    private readonly string directory;
    private readonly string socket;
    private readonly Process process;

    public DaemonProcessShould()
    {
        directory = Directory.CreateTempSubdirectory("cs-").FullName;
        socket = Path.Combine(directory, "d.sock");
        process = Start(socket);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        if (!process.HasExited) process.Kill(entireProcessTree: true);

        process.WaitForExit();
        process.Dispose();
        Directory.Delete(directory, recursive: true);
    }

    [Theory]
    [InlineData(false, 0)]
    [InlineData(true, 75)]
    public async Task exit_with_the_code_the_stop_request_asks_for(bool restart, int expected)
    {
        await using var client = UnixSocketIpc.CreateClient(socket);
        await ConnectWhenRunningAsync(client);

        var reply = await client.SendAsync(new StopDaemon(restart), Token);
        await process.WaitForExitAsync(Token).WaitAsync(TimeSpan.FromSeconds(30), Token);

        reply.ShouldBeOfType<Ok<CommandResult, IpcError>>().Value.Outcome.ShouldBe(CommandOutcome.Accepted);
        process.ExitCode.ShouldBe(expected);
    }

    private Process Start(string socket)
    {
        var info = new ProcessStartInfo("dotnet", Path.Combine(AppContext.BaseDirectory, "AStarDev.CloudSync.Daemon.dll")) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        info.Environment["Ipc__SocketPath"] = socket;
        info.Environment["Database__Path"] = Path.Combine(directory, "cloudsync.db");
        info.Environment["Telemetry__Database__Path"] = Path.Combine(directory, "telemetry.db");

        return Process.Start(info) ?? throw new InvalidOperationException("The daemon process did not start.");
    }

    private static async Task ConnectWhenRunningAsync(IIpcClient client)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(30);
        var connected = false;

        while (DateTimeOffset.UtcNow < deadline)
        {
            connected = connected || (await client.ConnectAsync(Token)) is Ok<Unit, IpcError>;
            if (connected && (await client.QueryAsync(new GetDaemonStatus(), Token)) is Ok<DaemonStatusView, IpcError> { Value.State: DaemonState.Running }) return;

            await Task.Delay(100, Token);
        }

        throw new TimeoutException("The daemon did not finish starting.");
    }
}
