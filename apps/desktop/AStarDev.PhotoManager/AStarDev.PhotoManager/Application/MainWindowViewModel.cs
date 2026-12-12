using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Duplicates;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;

namespace AStarDev.PhotoManager.Application;

/// <summary>The main window: the CloudSync link and photo index status above the statistics dashboard, the photo grid and the duplicate review.</summary>
/// <param name="daemon">The CloudSync link status.</param>
/// <param name="dashboard">The statistics dashboard.</param>
/// <param name="photoIndex">The photo index's progress.</param>
/// <param name="photoMetadata">The metadata worker's progress and its pause button.</param>
/// <param name="perceptualHashes">The perceptual hash worker's progress and its pause button.</param>
/// <param name="photos">The photo grid and viewer.</param>
/// <param name="duplicates">The duplicate review.</param>
internal sealed class MainWindowViewModel(
    DaemonLinkViewModel daemon,
    DashboardViewModel dashboard,
    PhotoIndexViewModel photoIndex,
    PhotoWorkerViewModel photoMetadata,
    PhotoWorkerViewModel perceptualHashes,
    PhotoGridViewModel photos,
    DuplicateReviewViewModel duplicates)
{
    /// <summary>The CloudSync link status.</summary>
    public DaemonLinkViewModel Daemon { get; } = daemon;

    /// <summary>The statistics dashboard.</summary>
    public DashboardViewModel Dashboard { get; } = dashboard;

    /// <summary>The photo index's progress.</summary>
    public PhotoIndexViewModel PhotoIndex { get; } = photoIndex;

    /// <summary>The metadata worker's progress and its pause button.</summary>
    public PhotoWorkerViewModel PhotoMetadata { get; } = photoMetadata;

    /// <summary>The perceptual hash worker's progress and its pause button.</summary>
    public PhotoWorkerViewModel PerceptualHashes { get; } = perceptualHashes;

    /// <summary>The photo grid and viewer.</summary>
    public PhotoGridViewModel Photos { get; } = photos;

    /// <summary>The duplicate review.</summary>
    public DuplicateReviewViewModel Duplicates { get; } = duplicates;
}
