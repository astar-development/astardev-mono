using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Dashboard;

/// <summary>What the dashboard shows.</summary>
/// <param name="Accounts">Every account, by name.</param>
/// <param name="Statistics">The figures of the chosen files.</param>
internal sealed record DashboardFigures(IReadOnlyList<AccountOption> Accounts, FileStatisticsView Statistics);

/// <summary>Works out the dashboard's figures. A failure is a message ready to show to the user.</summary>
internal interface IFileStatistics
{
    /// <summary>Reads the figures.</summary>
    /// <param name="accountId">Only count the files of this account; <see langword="null"/> counts every account.</param>
    /// <param name="photosOnly">Whether only photos are counted.</param>
    /// <param name="largestCount">How many of the largest files to list.</param>
    Task<Result<DashboardFigures, string>> ReadAsync(Guid? accountId, bool photosOnly, int largestCount, CancellationToken cancellationToken);
}
