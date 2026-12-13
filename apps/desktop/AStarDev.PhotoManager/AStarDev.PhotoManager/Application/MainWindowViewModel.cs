using AStarDev.PhotoManager.Albums;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Cleanup;
using AStarDev.PhotoManager.Duplicates;
using AStarDev.PhotoManager.Events;
using AStarDev.PhotoManager.Memories;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Photos;
using AStarDev.PhotoManager.Search;
using AStarDev.PhotoManager.People;
using AStarDev.PhotoManager.Settings;
using AStarDev.PhotoManager.Tags;
using AStarDev.PhotoManager.Map;
using AStarDev.PhotoManager.Timeline;
using AStarDev.PhotoManager.Wallpaper;
using AStarDev.PhotoManager.Storage;
using CommunityToolkit.Mvvm.ComponentModel;

namespace AStarDev.PhotoManager.Application;

/// <summary>
/// The main window: the CloudSync link and photo index status above the day's memories, the statistics dashboard, the photo grid, the timeline, photo search, the duplicate review, the wallpaper settings and the settings page.
/// It opens on the memories; <see cref="ShowMemories"/> goes back to them, such as from a notification.
/// </summary>
/// <param name="daemon">The CloudSync link status.</param>
/// <param name="dashboard">The statistics dashboard.</param>
/// <param name="photoIndex">The photo index's progress.</param>
/// <param name="photoMetadata">The metadata worker's progress and its pause button.</param>
/// <param name="perceptualHashes">The perceptual hash worker's progress and its pause button.</param>
/// <param name="clipEmbeddings">The CLIP embedding worker's progress and its pause button.</param>
/// <param name="faces">The face worker's progress and its pause button.</param>
/// <param name="quality">The photo quality worker's progress and its pause button.</param>
/// <param name="videos">The video worker's progress and its pause button.</param>
/// <param name="photos">The photo grid and viewer.</param>
/// <param name="timeline">The timeline.</param>
/// <param name="map">The map of photos by where they were taken.</param>
/// <param name="search">Photo search.</param>
/// <param name="duplicates">The duplicate review.</param>
/// <param name="cleanup">The clean-up review.</param>
/// <param name="events">The events and trips.</param>
/// <param name="memories">The day's memories.</param>
/// <param name="wallpaper">The rotating desktop wallpaper.</param>
/// <param name="memoriesNotification">The daily memories notification; the composition root wires its click to <see cref="ShowMemories"/>.</param>
/// <param name="people">The people screen.</param>
/// <param name="tags">The AI tag review.</param>
/// <param name="settings">The settings page, with the AI models.</param>
internal sealed partial class MainWindowViewModel(
    DaemonLinkViewModel daemon,
    DashboardViewModel dashboard,
    PhotoIndexViewModel photoIndex,
    PhotoWorkerViewModel photoMetadata,
    PhotoWorkerViewModel perceptualHashes,
    PhotoWorkerViewModel clipEmbeddings,
    PhotoWorkerViewModel faces,
    PhotoWorkerViewModel quality,
    PhotoWorkerViewModel videos,
    PhotoGridViewModel photos,
    TimelineViewModel timeline,
    MapViewModel map,
    PhotoSearchViewModel search,
    DuplicateReviewViewModel duplicates,
    CleanupReviewViewModel cleanup,
    EventsViewModel events,
    AlbumsViewModel albums,
    StorageReportViewModel storage,
    MemoriesViewModel memories,
    WallpaperViewModel wallpaper,
    MemoriesNotificationViewModel memoriesNotification,
    PeopleViewModel people,
    TagReviewViewModel tags,
    SettingsViewModel settings) : ObservableObject
{
    /// <summary>The index of the memories tab.</summary>
    public const int MemoriesTab = 0;

    /// <summary>The index of the dashboard tab.</summary>
    public const int DashboardTab = 1;

    /// <summary>The index of the photo grid tab.</summary>
    public const int PhotosTab = 2;

    /// <summary>The index of the timeline tab.</summary>
    public const int TimelineTab = 3;

    /// <summary>The index of the map tab.</summary>
    public const int MapTab = 4;

    /// <summary>The index of the photo search tab.</summary>
    public const int SearchTab = 5;

    /// <summary>The index of the duplicate review tab.</summary>
    public const int DuplicatesTab = 6;

    /// <summary>The albums tab's index.</summary>
    public const int AlbumsTab = 9;

    /// <summary>The clean-up tab's index.</summary>
    public const int CleanupTab = 7;

    /// <summary>The storage report tab's index.</summary>
    public const int StorageTab = 10;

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

    /// <summary>The CLIP embedding worker's progress and its pause button.</summary>
    public PhotoWorkerViewModel ClipEmbeddings { get; } = clipEmbeddings;

    /// <summary>The face worker's progress and its pause button.</summary>
    public PhotoWorkerViewModel Faces { get; } = faces;

    /// <summary>The photo quality worker's progress and its pause button.</summary>
    public PhotoWorkerViewModel Quality { get; } = quality;

    /// <summary>The video worker's progress and its pause button.</summary>
    public PhotoWorkerViewModel Videos { get; } = videos;

    /// <summary>The photo grid and viewer.</summary>
    public PhotoGridViewModel Photos { get; } = photos;

    /// <summary>The timeline.</summary>
    public TimelineViewModel Timeline { get; } = timeline;

    /// <summary>The map of photos by where they were taken.</summary>
    public MapViewModel Map { get; } = map;

    /// <summary>Photo search.</summary>
    public PhotoSearchViewModel Search { get; } = search;

    /// <summary>The duplicate review.</summary>
    public DuplicateReviewViewModel Duplicates { get; } = duplicates;

    /// <summary>The clean-up review.</summary>
    public CleanupReviewViewModel Cleanup { get; } = cleanup;

    /// <summary>The events and trips.</summary>
    public EventsViewModel Events { get; } = events;

    /// <summary>The albums screen.</summary>
    public AlbumsViewModel Albums { get; } = albums;

    /// <summary>The storage report.</summary>
    public StorageReportViewModel Storage { get; } = storage;

    /// <summary>The day's memories.</summary>
    public MemoriesViewModel Memories { get; } = memories;

    /// <summary>The rotating desktop wallpaper.</summary>
    public WallpaperViewModel Wallpaper { get; } = wallpaper;

    /// <summary>The daily memories notification's settings and in-app check.</summary>
    public MemoriesNotificationViewModel MemoriesNotification { get; } = memoriesNotification;

    /// <summary>The people screen.</summary>
    public PeopleViewModel People { get; } = people;

    /// <summary>The AI tag review.</summary>
    public TagReviewViewModel Tags { get; } = tags;

    /// <summary>The settings page, with the AI models.</summary>
    public SettingsViewModel Settings { get; } = settings;

    /// <summary>Raised by <see cref="ShowMemories"/>, so the window comes to the front.</summary>
    public event EventHandler? ShowRequested;

    /// <summary>The index of the tab shown; <see cref="MemoriesTab"/> when the window opens.</summary>
    [ObservableProperty]
    public partial int SelectedTab { get; set; } = MemoriesTab;

    /// <summary>Saves a search, or the photos picked on the timeline, as an album and shows it on the albums tab.</summary>
    /// <param name="source">The screen whose view becomes the album.</param>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task SaveAsAlbumAsync(IAlbumSource source, CancellationToken cancellationToken)
    {
        await Albums.SaveAsAlbumCommand.ExecuteAsync(source);
        SelectedTab = AlbumsTab;
    }

    /// <summary>Opens the review screen for one reason of the storage report: duplicates or clean-up, showing that kind.</summary>
    /// <param name="reason">The reason followed.</param>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void OpenReview(SavingReason reason)
    {
        var (tab, duplicateKind, cleanupKind) = ReviewFor(reason);
        if (duplicateKind is { } duplicates) Duplicates.SelectedKind = Duplicates.Kinds.First(option => option.Kind == duplicates);
        if (cleanupKind is { } cleanup) Cleanup.SelectedKind = Cleanup.Kinds.First(option => option.Kind == cleanup);
        SelectedTab = tab;
    }

    /// <summary>The tab and the kind it shows that review the space a storage report reason could save.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The duplicates tab with a duplicate kind, or the clean-up tab with a clean-up kind.</returns>
    internal static (int Tab, DuplicateKind? Duplicates, CleanupKind? Cleanup) ReviewFor(SavingReason reason) => reason switch
    {
        SavingReason.ExactDuplicates => (DuplicatesTab, DuplicateKind.Exact, null),
        SavingReason.SimilarShots => (DuplicatesTab, DuplicateKind.Similar, null),
        SavingReason.Bursts => (DuplicatesTab, DuplicateKind.Burst, null),
        SavingReason.Screenshots => (CleanupTab, null, CleanupKind.Screenshots),
        SavingReason.Blurry => (CleanupTab, null, CleanupKind.Blurry),
        _ => (CleanupTab, null, CleanupKind.LargeVideos)
    };

    partial void OnSelectedTabChanged(int value)
    {
        // The duplicate and clean-up results may have changed since the report was last read.
        if (value == StorageTab) Storage.RefreshCommand.Execute(null);
    }

    /// <summary>Shows the day's memories and asks the window to come to the front.</summary>
    public void ShowMemories()
    {
        SelectedTab = MemoriesTab;
        ShowRequested?.Invoke(this, EventArgs.Empty);
    }
}
