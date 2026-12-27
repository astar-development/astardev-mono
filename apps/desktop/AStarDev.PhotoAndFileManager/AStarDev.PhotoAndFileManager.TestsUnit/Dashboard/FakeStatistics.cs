using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Dashboard;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Dashboard;

/// <summary>Answers the dashboard from memory.</summary>
internal sealed class FakeStatistics : IFileStatistics
{
    public List<AccountOption> Accounts { get; } = [];

    public FileStatisticsView Statistics { get; set; } = new(0, 0, new NewFilesView(0, 0, 0), [], [], [], [], 0);

    /// <summary>When set, every read fails with this message.</summary>
    public string? Failure { get; set; }

    /// <summary>Every read asked for, oldest first.</summary>
    public List<(Guid? AccountId, bool PhotosOnly, int LargestCount)> Asked { get; } = [];

    public Task<Result<DashboardFigures, string>> ReadAsync(Guid? accountId, bool photosOnly, int largestCount, CancellationToken cancellationToken)
    {
        Asked.Add((accountId, photosOnly, largestCount));

        return Task.FromResult<Result<DashboardFigures, string>>(Failure is { } reason ? reason : new DashboardFigures([.. Accounts], Statistics));
    }
}
