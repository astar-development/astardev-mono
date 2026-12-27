using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.Configuration;

namespace AStarDev.PhotoAndFileManager.Daemon;

/// <summary>Finds and opens the CloudSync Daemon's IPC socket. The photo and file manager reaches CloudSync through IPC only.</summary>
internal static class DaemonConnection
{
    /// <summary>The configuration key that overrides the socket path; Aspire sets it as <c>Ipc__SocketPath</c>.</summary>
    public const string SocketPathKey = "Ipc:SocketPath";

    /// <summary>How soon to try again while the Daemon is not reachable, so a CloudSync that starts later is picked up within seconds.</summary>
    public static readonly TimeSpan RetryInterval = TimeSpan.FromSeconds(15);

    /// <summary>
    /// The Daemon's socket: <see cref="SocketPathKey"/> when set, else <c>$XDG_RUNTIME_DIR/astardev-cloudsync/daemon.sock</c>, with
    /// <c>/tmp/{user}</c> in place of a missing <c>XDG_RUNTIME_DIR</c>. A copy of the CloudSync UI's rule, which the photo and file manager may not reference.
    /// </summary>
    public static string SocketPath(IConfiguration configuration, string? xdgRuntimeDir)
        => configuration[SocketPathKey] is { Length: > 0 } configured
            ? configured
            : Path.Combine(string.IsNullOrWhiteSpace(xdgRuntimeDir) ? Path.Combine(Path.GetTempPath(), Environment.UserName) : xdgRuntimeDir, "astardev-cloudsync", "daemon.sock");

    /// <summary>Connects a new client and checks with <see cref="GetDaemonStatus"/> that the Daemon has finished starting.</summary>
    /// <returns>The connected client, which the caller disposes; or the failure, when the Daemon is not reachable or not running yet.</returns>
    public static async Task<Result<IIpcClient, IpcError>> OpenAsync(Func<IIpcClient> create, CancellationToken cancellationToken)
    {
        var client = create();
        var opened = (await (await client.ConnectAsync(cancellationToken)).BindAsync(_ => client.QueryAsync(new GetDaemonStatus(), cancellationToken)))
            .Bind(Result<IIpcClient, IpcError> (status) => status.State == DaemonState.Running
                ? new Ok<IIpcClient, IpcError>(client)
                : new Fail<IIpcClient, IpcError>(new ConnectionFailed($"The CloudSync daemon is {status.State}.")));
        if (opened is Fail<IIpcClient, IpcError>) await client.DisposeAsync();

        return opened;
    }
}
