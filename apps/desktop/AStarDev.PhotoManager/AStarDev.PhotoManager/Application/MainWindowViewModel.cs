using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;

namespace AStarDev.PhotoManager.Application;

/// <summary>The main window: the CloudSync link status above the statistics dashboard.</summary>
/// <param name="daemon">The CloudSync link status.</param>
/// <param name="dashboard">The statistics dashboard.</param>
internal sealed class MainWindowViewModel(DaemonLinkViewModel daemon, DashboardViewModel dashboard)
{
    /// <summary>The CloudSync link status.</summary>
    public DaemonLinkViewModel Daemon { get; } = daemon;

    /// <summary>The statistics dashboard.</summary>
    public DashboardViewModel Dashboard { get; } = dashboard;
}
