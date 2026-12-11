using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.PhotoIndex;

namespace AStarDev.PhotoManager.Application;

/// <summary>The main window: the CloudSync link and photo index status above the statistics dashboard.</summary>
/// <param name="daemon">The CloudSync link status.</param>
/// <param name="dashboard">The statistics dashboard.</param>
/// <param name="photoIndex">The photo index's progress.</param>
internal sealed class MainWindowViewModel(DaemonLinkViewModel daemon, DashboardViewModel dashboard, PhotoIndexViewModel photoIndex)
{
    /// <summary>The CloudSync link status.</summary>
    public DaemonLinkViewModel Daemon { get; } = daemon;

    /// <summary>The statistics dashboard.</summary>
    public DashboardViewModel Dashboard { get; } = dashboard;

    /// <summary>The photo index's progress.</summary>
    public PhotoIndexViewModel PhotoIndex { get; } = photoIndex;
}
