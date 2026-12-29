using AStarDev.PhotoAndFileManager.Albums;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Classification.Screen;
using AStarDev.PhotoAndFileManager.Cleanup;
using AStarDev.PhotoAndFileManager.Duplicates;
using AStarDev.PhotoAndFileManager.Events;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.Photos;
using AStarDev.PhotoAndFileManager.Search;
using AStarDev.PhotoAndFileManager.People;
using AStarDev.PhotoAndFileManager.Settings;
using AStarDev.PhotoAndFileManager.Tags;
using AStarDev.PhotoAndFileManager.Map;
using AStarDev.PhotoAndFileManager.Timeline;
using AStarDev.PhotoAndFileManager.Wallpaper;
using AStarDev.PhotoAndFileManager.Storage;
using AStarDev.PhotoAndFileManager.Localisation;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>
/// The main window's grouped navigation and screens.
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
/// <param name="classifications">The categories and terms.</param>
/// <param name="settings">The settings page, with the AI models.</param>
/// <param name="localisation">The navigation titles and worker-summary text.</param>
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
    ClassificationsViewModel classifications,
    SettingsViewModel settings,
    LocalisationService localisation) : ObservableObject
{
    /// <summary>The Memories tab within Home.</summary>
    public const int HomeMemoriesTab = 0;

    /// <summary>The Dashboard tab within Home.</summary>
    public const int HomeDashboardTab = 1;

    /// <summary>The Photos tab within Browse.</summary>
    public const int BrowsePhotosTab = 0;

    /// <summary>The Timeline tab within Browse.</summary>
    public const int BrowseTimelineTab = 1;

    /// <summary>The Map tab within Browse.</summary>
    public const int BrowseMapTab = 2;

    /// <summary>The Search tab within Browse.</summary>
    public const int BrowseSearchTab = 3;

    /// <summary>The Events tab within Organise.</summary>
    public const int OrganiseEventsTab = 0;

    /// <summary>The Albums tab within Organise.</summary>
    public const int OrganiseAlbumsTab = 1;

    /// <summary>The People tab within Organise.</summary>
    public const int OrganisePeopleTab = 2;

    /// <summary>The tag review tab within Organise.</summary>
    public const int OrganiseTagsTab = 3;

    /// <summary>The Classifications tab within Organise.</summary>
    public const int OrganiseClassificationsTab = 4;

    /// <summary>The duplicate review tab within Review.</summary>
    public const int ReviewDuplicatesTab = 0;

    /// <summary>The clean-up tab within Review.</summary>
    public const int ReviewCleanupTab = 1;

    /// <summary>The storage report tab within Review.</summary>
    public const int ReviewStorageTab = 2;

    /// <summary>The Wallpaper tab within Personalise.</summary>
    public const int PersonaliseWallpaperTab = 0;

    /// <summary>The notification preferences tab within Personalise.</summary>
    public const int PersonaliseNotificationsTab = 1;

    /// <summary>The settings tab within System.</summary>
    public const int SystemSettingsTab = 0;

    /// <summary>The indexing tab within System.</summary>
    public const int SystemIndexingTab = 1;

    /// <summary>The grouped destinations shown in the navigation rail.</summary>
    public IReadOnlyList<MainWindowDestination> Destinations { get; } =
    [
        new(MainWindowArea.Home, "🏠", localisation.Get(PhotoManagerText.NavigationHome)),
        new(MainWindowArea.Browse, "🖼️", localisation.Get(PhotoManagerText.NavigationBrowse)),
        new(MainWindowArea.Organise, "🗂️", localisation.Get(PhotoManagerText.NavigationOrganise)),
        new(MainWindowArea.Review, "🔎", localisation.Get(PhotoManagerText.NavigationReview)),
        new(MainWindowArea.Personalise, "🎨", localisation.Get(PhotoManagerText.NavigationPersonalise)),
        new(MainWindowArea.System, "⚙️", localisation.Get(PhotoManagerText.NavigationSystem))
    ];

    private MainWindowDestination? selectedDestination;

    /// <summary>The rail destination whose group is shown.</summary>
    public MainWindowDestination SelectedDestination
    {
        get => selectedDestination ?? Destinations[0];
        set
        {
            if (value is not null && SetProperty(ref selectedDestination, value)) OnSelectedDestinationChanged(value);
        }
    }

    /// <summary>The selected tab within Home; Memories is shown initially.</summary>
    [ObservableProperty]
    public partial int SelectedHomeTab { get; set; } = HomeMemoriesTab;

    /// <summary>The selected tab within Browse.</summary>
    [ObservableProperty]
    public partial int SelectedBrowseTab { get; set; } = BrowsePhotosTab;

    /// <summary>The selected tab within Organise.</summary>
    [ObservableProperty]
    public partial int SelectedOrganiseTab { get; set; } = OrganiseEventsTab;

    /// <summary>The selected tab within Review.</summary>
    [ObservableProperty]
    public partial int SelectedReviewTab { get; set; } = ReviewDuplicatesTab;

    /// <summary>The selected tab within Personalise.</summary>
    [ObservableProperty]
    public partial int SelectedPersonaliseTab { get; set; } = PersonaliseWallpaperTab;

    /// <summary>The selected tab within System.</summary>
    [ObservableProperty]
    public partial int SelectedSystemTab { get; set; } = SystemSettingsTab;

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

    /// <summary>The compact status of background photo workers.</summary>
    public PhotoWorkerSummaryViewModel WorkerSummary { get; } = new(
        [photoMetadata, perceptualHashes, clipEmbeddings, faces, quality, videos], localisation);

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

    /// <summary>The categories and terms.</summary>
    public ClassificationsViewModel Classifications { get; } = classifications;

    /// <summary>The settings page, with the AI models.</summary>
    public SettingsViewModel Settings { get; } = settings;

    /// <summary>Raised by <see cref="ShowMemories"/>, so the window shows and comes to the front, also from the tray.</summary>
    public event EventHandler? ShowRequested;

    /// <summary>Saves a search, or the photos picked on the timeline, as an album and shows it on the albums tab.</summary>
    /// <param name="source">The screen whose view becomes the album.</param>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private async Task SaveAsAlbumAsync(IAlbumSource source, CancellationToken cancellationToken)
    {
        await Albums.SaveAsAlbumCommand.ExecuteAsync(source);
        SelectedOrganiseTab = OrganiseAlbumsTab;
        SelectedDestination = Destination(MainWindowArea.Organise);
    }

    /// <summary>Opens the review screen for one reason of the storage report: duplicates or clean-up, showing that kind.</summary>
    /// <param name="reason">The reason followed.</param>
    [CommunityToolkit.Mvvm.Input.RelayCommand]
    private void OpenReview(SavingReason reason)
    {
        var (tab, duplicateKind, cleanupKind) = ReviewFor(reason);
        if (duplicateKind is { } duplicates) Duplicates.SelectedKind = Duplicates.Kinds.First(option => option.Kind == duplicates);
        if (cleanupKind is { } cleanup) Cleanup.SelectedKind = Cleanup.Kinds.First(option => option.Kind == cleanup);
        SelectedReviewTab = tab;
        SelectedDestination = Destination(MainWindowArea.Review);
    }

    /// <summary>The tab and the kind it shows that review the space a storage report reason could save.</summary>
    /// <param name="reason">The reason.</param>
    /// <returns>The duplicates tab with a duplicate kind, or the clean-up tab with a clean-up kind.</returns>
    internal static (int Tab, DuplicateKind? Duplicates, CleanupKind? Cleanup) ReviewFor(SavingReason reason) => reason switch
    {
        SavingReason.ExactDuplicates => (ReviewDuplicatesTab, DuplicateKind.Exact, null),
        SavingReason.SimilarShots => (ReviewDuplicatesTab, DuplicateKind.Similar, null),
        SavingReason.Bursts => (ReviewDuplicatesTab, DuplicateKind.Burst, null),
        SavingReason.Screenshots => (ReviewCleanupTab, null, CleanupKind.Screenshots),
        SavingReason.Blurry => (ReviewCleanupTab, null, CleanupKind.Blurry),
        _ => (ReviewCleanupTab, null, CleanupKind.LargeVideos)
    };

    partial void OnSelectedReviewTabChanged(int value)
    {
        // The duplicate and clean-up results may have changed since the report was last read.
        if (value == ReviewStorageTab) Storage.RefreshCommand.Execute(null);
    }

    partial void OnSelectedOrganiseTabChanged(int value)
    {
        // Files may have been classified since the terms were last read.
        if (value == OrganiseClassificationsTab) Classifications.OpenCommand.Execute(null);
    }

    private void OnSelectedDestinationChanged(MainWindowDestination value)
    {
        if (value.Area == MainWindowArea.Organise && SelectedOrganiseTab == OrganiseClassificationsTab) Classifications.OpenCommand.Execute(null);
        if (value.Area == MainWindowArea.Review && SelectedReviewTab == ReviewStorageTab) Storage.RefreshCommand.Execute(null);
    }

    [RelayCommand]
    private void ShowIndexing()
    {
        SelectedSystemTab = SystemIndexingTab;
        SelectedDestination = Destination(MainWindowArea.System);
    }

    /// <summary>Shows the day's memories and asks the window to come to the front.</summary>
    public void ShowMemories()
    {
        SelectedHomeTab = HomeMemoriesTab;
        SelectedDestination = Destination(MainWindowArea.Home);
        ShowRequested?.Invoke(this, EventArgs.Empty);
    }

    private MainWindowDestination Destination(MainWindowArea area) => Destinations.First(destination => destination.Area == area);
}
