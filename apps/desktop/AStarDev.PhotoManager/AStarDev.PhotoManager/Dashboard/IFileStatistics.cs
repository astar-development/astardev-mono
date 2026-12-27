using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.Dashboard;

/// <summary>What the dashboard shows.</summary>
/// <param name="Accounts">Every account, by name.</param>
/// <param name="Statistics">The figures of the chosen files.</param>
internal sealed record DashboardFigures(IReadOnlyList<AccountOption> Accounts, FileStatisticsView Statistics);

/// <summary>Why the figures could not be read.</summary>
/// <param name="Message">The reason, ready to show to the user.</param>
/// <param name="RetrySoon">Whether to try again soon, because CloudSync is not running.</param>
internal sealed record StatisticsFailure(string Message, bool RetrySoon);

/// <summary>Works out the dashboard's figures.</summary>
internal interface IFileStatistics
{
    /// <summary>Reads the figures.</summary>
    /// <param name="accountId">Only count the files of this account; <see langword="null"/> counts every account.</param>
    /// <param name="photosOnly">Whether only photos are counted.</param>
    /// <param name="largestCount">How many of the largest files to list.</param>
    Task<Result<DashboardFigures, StatisticsFailure>> ReadAsync(Guid? accountId, bool photosOnly, int largestCount, CancellationToken cancellationToken);
}
