using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Localisation;

namespace AStarDev.PhotoManager.Dashboard;

/// <summary>Asks CloudSync for the figures, over a connection of its own each time, until the photo manager holds the terms itself; <see cref="IndexFileStatistics"/> then takes over and this goes.</summary>
/// <param name="create">Creates a new, unconnected IPC client.</param>
/// <param name="localisation">The texts.</param>
internal sealed class CloudSyncFileStatistics(Func<IIpcClient> create, LocalisationService localisation) : IFileStatistics
{
    /// <inheritdoc/>
    public async Task<Result<DashboardFigures, StatisticsFailure>> ReadAsync(Guid? accountId, bool photosOnly, int largestCount, CancellationToken cancellationToken)
    {
        if (await DaemonConnection.OpenAsync(create, cancellationToken) is not Ok<IIpcClient, IpcError> connected) return new StatisticsFailure(localisation.Get(PhotoManagerText.Unavailable), true);

        await using var client = connected.Value;

        return (await (await client.QueryAsync(new GetAccounts(), cancellationToken))
            .BindAsync(async Task<Result<DashboardFigures, IpcError>> (accounts) => (await client.QueryAsync(new GetFileStatistics(accountId, photosOnly, largestCount), cancellationToken))
                .Map(statistics => new DashboardFigures([.. accounts.Accounts.OrderBy(account => account.DisplayName, StringComparer.OrdinalIgnoreCase).Select(account => new AccountOption(account.Id, account.DisplayName))], statistics))))
            .MapError(Failed);
    }

    private StatisticsFailure Failed(IpcError error) => new(localisation.Format(PhotoManagerText.StatisticsFailed, ("reason", error switch
    {
        HandlerFailed failed => failed.Message,
        ConnectionFailed failed => failed.Reason,
        ConnectionLost lost => lost.Reason,
        _ => localisation.Get(PhotoManagerText.Unavailable)
    })), false);
}
