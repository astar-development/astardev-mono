using AStarDev.PhotoManager.Daemon;

namespace AStarDev.PhotoManager.Application;

/// <summary>The main window: the CloudSync link status above an empty dashboard, which the statistics fill in later.</summary>
/// <param name="daemon">The CloudSync link status.</param>
internal sealed class MainWindowViewModel(DaemonLinkViewModel daemon)
{
    /// <summary>The CloudSync link status.</summary>
    public DaemonLinkViewModel Daemon { get; } = daemon;
}
