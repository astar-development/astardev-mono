using AStarDev.CloudSync.IPC;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Routes for connecting accounts and reading what their providers offer.</summary>
internal sealed class AccountRoutes(ConnectAccountHandler connectAccount, DisconnectAccountHandler disconnectAccount, AccountsQuery accounts, RootSummaryQuery rootSummary, DriveInfoQuery driveInfo, RemoteFoldersQuery remoteFolders, ProvidersQuery providers) : IIpcRouteGroup
{
    /// <inheritdoc/>
    public void Map(IIpcServer server)
    {
        server.MapCommand<ConnectAccount>(connectAccount.HandleAsync);
        server.MapCommand<DisconnectAccount>(disconnectAccount.HandleAsync);
        server.MapQuery<GetAccounts, AccountsView>(accounts.HandleAsync);
        server.MapQuery<GetRemoteRootSummary, RemoteRootSummaryView>(rootSummary.HandleAsync);
        server.MapQuery<GetDriveInfo, DriveInfoView>(driveInfo.HandleAsync);
        server.MapQuery<GetRemoteFolders, RemoteFoldersView>(remoteFolders.HandleAsync);
        server.MapQuery<GetProviders, ProvidersView>(providers.HandleAsync);
    }
}
