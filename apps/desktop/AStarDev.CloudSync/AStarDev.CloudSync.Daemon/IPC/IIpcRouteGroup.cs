using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>The IPC handlers of one responsibility. <see cref="IpcHostedService"/> maps every registered group before the daemon reports running.</summary>
internal interface IIpcRouteGroup
{
    /// <summary>Maps this group's command and query handlers onto <paramref name="server"/>.</summary>
    void Map(IIpcServer server);
}
