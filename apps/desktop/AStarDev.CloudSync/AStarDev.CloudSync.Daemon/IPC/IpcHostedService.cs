using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Serves the IPC contract. Registered after <see cref="StartupHostedService"/>: <see cref="StatusChannelStage"/> already listens, answering only <see cref="GetDaemonStatus"/>; every other handler is mapped here, once every recovery stage has finished.</summary>
internal sealed class IpcHostedService(IIpcServer server, IEnumerable<IIpcRouteGroup> routeGroups, StartupProgress progress) : IHostedService
{
    /// <inheritdoc/>
    /// <remarks>Maps every route group, then reports the daemon <see cref="DaemonState.Running"/> to subscribed UIs.</remarks>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await progress.ReportAsync(StartupStep.AcceptingConnections, cancellationToken);
        foreach (var routeGroup in routeGroups) routeGroup.Map(server);
        await progress.ReadyAsync(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken) => _ = await server.StopAsync(cancellationToken);
}
