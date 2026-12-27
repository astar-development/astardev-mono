using AStarDev.SingleInstance;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.Desktop.Theming;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoManager.Ai;
using AStarDev.PhotoManager.Albums;
using AStarDev.PhotoManager.Application;
using AStarDev.PhotoManager.Classification;
using AStarDev.PhotoManager.Classification.Engine;
using AStarDev.PhotoManager.Classification.Requests;
using AStarDev.PhotoManager.Classification.Screen;
using AStarDev.PhotoManager.Classification.Seeding;
using AStarDev.PhotoManager.Classification.Suggestions;
using AStarDev.PhotoManager.Classification.Transfer;
using AStarDev.PhotoManager.Cleanup;
using AStarDev.PhotoManager.Contracts;
using AStarDev.PhotoManager.Daemon;
using AStarDev.PhotoManager.Events;
using AStarDev.PhotoManager.Storage;
using AStarDev.PhotoManager.Export;
using AStarDev.PhotoManager.Dashboard;
using AStarDev.PhotoManager.Duplicates;
using AStarDev.PhotoManager.Localisation;
using AStarDev.PhotoManager.Map;
using AStarDev.PhotoManager.Memories;
using AStarDev.PhotoManager.PhotoIndex;
using AStarDev.PhotoManager.Places;
using AStarDev.PhotoManager.Photos;
using AStarDev.PhotoManager.Schedule;
using AStarDev.PhotoManager.Search;
using AStarDev.PhotoManager.People;
using AStarDev.PhotoManager.Settings;
using AStarDev.PhotoManager.Tags;
using AStarDev.PhotoManager.Videos;
using AStarDev.PhotoManager.Timeline;
using AStarDev.PhotoManager.Wallpaper;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoManager.Composition;

/// <summary>The photo manager's service graph in one place, so the application and the tests compose the same services.</summary>
internal static class PhotoManagerServiceCollectionExtensions
{
    /// <summary>The <c>service.name</c> the photo manager's telemetry is reported under.</summary>
    public const string ServiceName = "astardev-photo-manager";

    /// <summary>The file name stem of the single-instance lock and hand-off socket.</summary>
    public const string InstanceName = "photomanager";

    /// <summary>Where the single-instance lock and socket live: <c>$XDG_RUNTIME_DIR/astardev</c>, else a per-user folder under the temp folder.</summary>
    /// <param name="xdgRuntimeDir">The <c>XDG_RUNTIME_DIR</c> value.</param>
    public static string InstanceFolder(string? xdgRuntimeDir)
        => Path.Combine(string.IsNullOrWhiteSpace(xdgRuntimeDir) ? Path.Combine(Path.GetTempPath(), Environment.UserName) : xdgRuntimeDir, "astardev");

    /// <summary>
    /// Registers the localised texts for the current UI culture, the CloudSync link over the Daemon's IPC socket (<c>Ipc:SocketPath</c>, else the CloudSync UI's default)
    /// the statistics dashboard, the photo index (its own database under <c>$XDG_DATA_HOME/astardev-photomanager/</c>, synced from the Daemon in the background
    /// every <c>PhotoIndex:SyncInterval</c>, five minutes by default), the photo metadata worker (<c>PhotoIndex:MetadataThreads</c> threads, 1 by default, at most 2)
    /// the perceptual hash worker (<c>PhotoIndex:HashThreads</c> threads, 1 by default, at most 2), the similar photo and burst finder (refreshed once hashing is idle),
    /// the CLIP embedding worker (<c>Ai:ClipThreads</c> photos at once, 1 by default, at most 2), the face worker (<c>Ai:FaceThreads</c>, likewise)
    /// the photo grid and viewer (thumbnails cached under <c>$XDG_CACHE_HOME/astardev-photomanager/thumbs</c>, capped at <c>PhotoIndex:ThumbnailCacheBytes</c>, 2 GiB by default)
    /// the map (OpenStreetMap tiles cached under <c>$XDG_CACHE_HOME/astardev-photomanager/tiles</c>, capped at <c>Map:TileCacheBytes</c>, 500 MiB by default)
    /// the duplicate review (exact copies, similar photos and bursts, with the user's decisions kept in the photo index, and its removal list saved through the platform's save dialog)
    /// each photo's country and town sent to CloudSync's Place category every <c>PhotoIndex:SyncInterval</c>
    /// the day's memories (place names from the embedded GeoNames gazetteer) and their daily notification (through <c>notify-send</c>), the rotating desktop wallpaper (set through <c>gsettings</c> on the desktop <c>XDG_CURRENT_DESKTOP</c> names)
    /// the systemd user timers that run the wallpaper and the memories notification while the app is closed (units under <c>$XDG_CONFIG_HOME/systemd/user/</c>)
    /// the AI models (downloaded on first use under <c>$XDG_DATA_HOME/astardev-photomanager/models</c> and run on the CPU with <c>Ai:Threads</c> threads, a quarter of the processors by default)
    /// the face grouper (faces grouped into people once the face worker is idle), the people screen and the people tag sender (named people as CloudSync <c>People</c> terms),
    /// the AI tagger (photos scored against CloudSync's Object, Colour, Clothing, Car and Scene terms every <c>PhotoIndex:SyncInterval</c>, accepted tags sent to CloudSync) and its review screen
    /// the socket other programs send tags to (<c>PhotoManager:SocketPath</c>), once classification is switched on
    /// the settings page, and the main window's view model. The photo manager never opens CloudSync's database.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddPhotoManager();
    /// </code>
    /// </example>
    public static IServiceCollection AddPhotoManager(this IServiceCollection services) =>
        services
            .AddSingleton(_ => LocalisationService.Load(typeof(PhotoManagerServiceCollectionExtensions).Assembly, CultureInfo.CurrentUICulture.Name))
            .AddSingleton(TimeProvider.System)
            .AddSingleInstance()
            .AddSingleton(_ => SingleInstanceOptionsFactory.Create(InstanceFolder(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")), InstanceName, null))
            .AddSingleton<Func<IIpcClient>>(provider =>
            {
                var socketPath = DaemonConnection.SocketPath(provider.GetRequiredService<IConfiguration>(), Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"));

                return () => UnixSocketIpc.CreateClient(socketPath);
            })
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<DaemonLinkViewModel>(provider, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            // CloudSync answers until the photo manager holds the terms itself.
            .AddSingleton<IFileStatistics>(provider => HoldsTerms(provider) ? ActivatorUtilities.CreateInstance<IndexFileStatistics>(provider) : ActivatorUtilities.CreateInstance<CloudSyncFileStatistics>(provider))
            .AddSingleton<IFileSearch>(provider => HoldsTerms(provider) ? ActivatorUtilities.CreateInstance<IndexFileSearch>(provider) : ActivatorUtilities.CreateInstance<CloudSyncFileSearch>(provider))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<DashboardViewModel>(provider, CultureInfo.CurrentCulture, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(provider => new PhotoDatabase(
                PhotoDatabase.DefaultPath(Environment.GetEnvironmentVariable("XDG_DATA_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                provider.GetRequiredService<ILoggerFactory>()))
            .AddSingleton<ClassificationStore>()
            .AddSingleton<ClassificationVocabularyProvider>()
            .AddSingleton(new FileClassifier([new ExtensionSignal(), new FolderSegmentSignal(), new DictionaryTermSignal()]))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PendingFileClassifier>(provider, HoldsTerms(provider)))
            .AddSingleton<Func<Result<ClassificationSeed, string>>>(ClassificationSeed.Shipped)
            .AddSingleton<ClassificationSeeder>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<Reclassifier>(provider))
            .AddSingleton<ClassificationSuggestions>()
            .AddSingleton<ClassificationTransfer>()
            .AddSingleton<ClassificationEditorViewModel>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<ClassificationSuggestionsViewModel>(provider, CultureInfo.CurrentCulture))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<ClassificationReclassifyViewModel>(provider, CultureInfo.CurrentCulture, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<IOpenFilePicker, AvaloniaOpenFilePicker>()
            .AddSingleton<ClassificationTransferViewModel>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<ClassificationsViewModel>(provider, CultureInfo.CurrentCulture, HoldsTerms(provider)))
            .AddHostedService(provider => ActivatorUtilities.CreateInstance<ClassificationStartup>(provider, HoldsTerms(provider)))
            .AddSingleton<ClassificationReady>()
            .AddSingleton<SyncedFolders>()
            .AddSingleton<TagRequestHandler>()
            .AddHostedService(provider => ActivatorUtilities.CreateInstance<TagRequestServer>(provider,
                PhotoManagerSocket.PathFor(provider.GetRequiredService<IConfiguration>()[PhotoManagerSocket.PathKey], Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"))))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoIndexSync>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(PhotoIndexSync.IntervalKey, PhotoIndexSync.DefaultInterval)))
            .AddHostedService(provider => provider.GetRequiredService<PhotoIndexSync>())
            .AddHostedService(provider => ActivatorUtilities.CreateInstance<PlaceTagSender>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(PhotoIndexSync.IntervalKey, PhotoIndexSync.DefaultInterval)))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoMetadataWorker>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(PhotoMetadataWorker.ThreadsKey, 1)))
            .AddHostedService(provider => provider.GetRequiredService<PhotoMetadataWorker>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PerceptualHashWorker>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(PerceptualHashWorker.ThreadsKey, 1)))
            .AddHostedService(provider => provider.GetRequiredService<PerceptualHashWorker>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<ClipEmbeddingWorker>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(ClipEmbeddingWorker.ThreadsKey, 1)))
            .AddHostedService(provider => provider.GetRequiredService<ClipEmbeddingWorker>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<FaceWorker>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(FaceWorker.ThreadsKey, 1)))
            .AddHostedService(provider => provider.GetRequiredService<FaceWorker>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoQualityWorker>(provider,
                Math.Clamp(provider.GetRequiredService<IConfiguration>().GetValue(PhotoQualityWorker.ThreadsKey, 1), 1, 2)))
            .AddHostedService(provider => provider.GetRequiredService<PhotoQualityWorker>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<ScreenshotFinder>(provider, (PhotoStageWorker)provider.GetRequiredService<PhotoMetadataWorker>()))
            .AddHostedService(provider => provider.GetRequiredService<ScreenshotFinder>())
            .AddSingleton(provider =>
            {
                var configuration = provider.GetRequiredService<IConfiguration>();

                return new EventRules(
                    TimeSpan.FromHours(configuration.GetValue(EventRules.GapHoursKey, EventRules.Default.Gap.TotalHours)),
                    configuration.GetValue(EventRules.JumpKilometresKey, EventRules.Default.JumpKilometres));
            })
            .AddSingleton(provider => new TripRules(provider.GetRequiredService<IConfiguration>().GetValue(TripDetection.AwayKilometresKey, TripDetection.DefaultAwayKilometres)))
            .AddSingleton<HomeSettings>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<EventFinder>(provider, (PhotoStageWorker)provider.GetRequiredService<PhotoMetadataWorker>()))
            .AddHostedService(provider => provider.GetRequiredService<EventFinder>())
            .AddSingleton<SimilarPhotos>()
            .AddHostedService<SimilarPhotosRefresher>()
            .AddKeyedSingleton(PhotoWorkerTexts.Metadata, (provider, _) => WorkerView<PhotoMetadataWorker>(provider, PhotoWorkerTexts.Metadata))
            .AddKeyedSingleton(PhotoWorkerTexts.PerceptualHashes, (provider, _) => WorkerView<PerceptualHashWorker>(provider, PhotoWorkerTexts.PerceptualHashes))
            .AddKeyedSingleton(PhotoWorkerTexts.ClipEmbeddings, (provider, _) => WorkerView<ClipEmbeddingWorker>(provider, PhotoWorkerTexts.ClipEmbeddings))
            .AddKeyedSingleton(PhotoWorkerTexts.Faces, (provider, _) => WorkerView<FaceWorker>(provider, PhotoWorkerTexts.Faces))
            .AddKeyedSingleton(PhotoWorkerTexts.Quality, (provider, _) => WorkerView<PhotoQualityWorker>(provider, PhotoWorkerTexts.Quality))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoIndexViewModel>(provider, CultureInfo.CurrentCulture, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(provider => new ThumbnailCache(
                ThumbnailCache.DefaultFolder(Environment.GetEnvironmentVariable("XDG_CACHE_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                provider.GetRequiredService<IConfiguration>().GetValue(ThumbnailCache.CapacityKey, ThumbnailCache.DefaultCapacity),
                provider.GetRequiredService<TimeProvider>(),
                provider.GetRequiredService<VideoFrames>()))
            .AddSingleton<VideoFrames>()
            .AddSingleton<VideoProbe>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<VideoMetadataWorker>(provider,
                Math.Clamp(provider.GetRequiredService<IConfiguration>().GetValue(VideoMetadataWorker.ThreadsKey, 1), 1, 2)))
            .AddHostedService(provider => provider.GetRequiredService<VideoMetadataWorker>())
            .AddKeyedSingleton(PhotoWorkerTexts.Videos, (provider, _) => WorkerView<VideoMetadataWorker>(provider, PhotoWorkerTexts.Videos))
            .AddSingleton<PhotoMarkStore>()
            .AddSingleton(provider => new MemoryPicker(provider.GetRequiredService<PhotoDatabase>(), provider.GetRequiredService<TimeProvider>(), Random.Shared))
            .AddSingleton<IFolderOpener, XdgFolderOpener>()
            .AddSingleton<Gazetteer>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<MemoriesViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoGridViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<PhotoTimeline>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<TimelineViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<PhotoMap>()
            .AddSingleton(provider => new MapTiles(
                TileCache.DefaultPath(Environment.GetEnvironmentVariable("XDG_CACHE_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                provider.GetRequiredService<IConfiguration>().GetValue(TileCache.CapacityKey, TileCache.DefaultCapacity)))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<MapViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoSearchViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<ExactDuplicates>()
            .AddSingleton<DuplicateReview>()
            .AddSingleton<ISaveFilePicker, AvaloniaSaveFilePicker>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<DuplicateReviewViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<AlbumStore>()
            .AddSingleton<PhotoExporter>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<EmailShare>(provider, EmailShare.DefaultFolder))
            .AddSingleton<IFolderPicker, AvaloniaFolderPicker>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<AlbumsViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<EventStore>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<EventsViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<CleanupReview>()
            .AddSingleton<StorageSavings>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<StorageReportViewModel>(provider, CultureInfo.CurrentCulture))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<CleanupReviewViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<IProcessRunner, ProcessRunner>()
            .AddSingleton(provider => new ScheduleInstaller(
                provider.GetRequiredService<IProcessRunner>(),
                ScheduleInstaller.DefaultFolder(Environment.GetEnvironmentVariable("XDG_CONFIG_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                MemoriesLaunch.CurrentCommand(),
                Environment.GetEnvironmentVariable("DOTNET_ROOT"),
                provider.GetRequiredService<ILogger<ScheduleInstaller>>()))
            .AddSingleton(provider => new WallpaperChanger(
                provider.GetRequiredService<PhotoDatabase>(),
                provider.GetRequiredService<MemoryPicker>(),
                provider.GetRequiredService<IProcessRunner>(),
                provider.GetRequiredService<TimeProvider>(),
                Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"),
                provider.GetRequiredService<ILogger<WallpaperChanger>>()))
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<WallpaperViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(provider => new ModelStore(
                ModelStore.DefaultFolder(Environment.GetEnvironmentVariable("XDG_DATA_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                ModelDownloads,
                provider.GetRequiredService<ILogger<ModelStore>>()))
            .AddSingleton(provider => new InferenceHost(provider.GetRequiredService<IConfiguration>().GetValue(InferenceHost.ThreadsKey, InferenceHost.DefaultThreads)))
            .AddSingleton<PeopleStore>()
            .AddSingleton<FaceGrouper>()
            .AddHostedService(provider => provider.GetRequiredService<FaceGrouper>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PersonTagSender>(provider,
                provider.GetRequiredService<IConfiguration>().GetValue(PhotoIndexSync.IntervalKey, PhotoIndexSync.DefaultInterval)))
            .AddHostedService(provider => provider.GetRequiredService<PersonTagSender>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PeopleViewModel>(provider, CultureInfo.CurrentCulture, (Func<Stream, IImage>)(stream => new Bitmap(stream)),
                (Func<FaceSummary, Option<byte[]>>)FaceCrop.Render, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<TagSettings>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<PhotoTagger>(provider,
                (Func<CancellationToken, Task<Result<Func<string, float[]>, string>>>)(async token =>
                    (await ClipTextEncoder.LoadAsync(provider.GetRequiredService<ModelStore>(), provider.GetRequiredService<InferenceHost>(), token)).Map(encoder => (Func<string, float[]>)encoder.Embed)),
                provider.GetRequiredService<IConfiguration>().GetValue(PhotoIndexSync.IntervalKey, PhotoIndexSync.DefaultInterval)))
            .AddHostedService(provider => provider.GetRequiredService<PhotoTagger>())
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<TagReviewViewModel>(provider, CultureInfo.CurrentCulture,
                (Func<Stream, IImage>)(stream => new Bitmap(stream)), (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(new ThemeSwitcher(ThemeCatalogue.LightAndDark))
            .AddSingleton<ThemeSettings>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<SettingsViewModel>(provider, CultureInfo.CurrentCulture, (Action<Action>)(action => Dispatcher.UIThread.Post(action)),
                (Action<string>)(theme => _ = provider.GetRequiredService<ThemeSwitcher>().Apply(theme))))
            .AddSingleton<IDesktopNotifier, NotifySendNotifier>()
            .AddSingleton<MemoriesNotifier>()
            .AddSingleton<MemoriesNotificationViewModel>()
            .AddSingleton(provider => ShowingMemoriesOnClick(new MainWindowViewModel(
                provider.GetRequiredService<DaemonLinkViewModel>(),
                provider.GetRequiredService<DashboardViewModel>(),
                provider.GetRequiredService<PhotoIndexViewModel>(),
                provider.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Metadata),
                provider.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.PerceptualHashes),
                provider.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.ClipEmbeddings),
                provider.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Faces),
                provider.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Quality),
                provider.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Videos),
                provider.GetRequiredService<PhotoGridViewModel>(),
                provider.GetRequiredService<TimelineViewModel>(),
                provider.GetRequiredService<MapViewModel>(),
                provider.GetRequiredService<PhotoSearchViewModel>(),
                provider.GetRequiredService<DuplicateReviewViewModel>(),
                provider.GetRequiredService<CleanupReviewViewModel>(),
                provider.GetRequiredService<EventsViewModel>(),
                provider.GetRequiredService<AlbumsViewModel>(),
                provider.GetRequiredService<StorageReportViewModel>(),
                provider.GetRequiredService<MemoriesViewModel>(),
                provider.GetRequiredService<WallpaperViewModel>(),
                provider.GetRequiredService<MemoriesNotificationViewModel>(),
                provider.GetRequiredService<PeopleViewModel>(),
                provider.GetRequiredService<TagReviewViewModel>(),
                provider.GetRequiredService<ClassificationsViewModel>(),
                provider.GetRequiredService<SettingsViewModel>(),
                provider.GetRequiredService<LocalisationService>())));

    // A model download can take minutes, so no overall timeout: the read loop stops on cancellation instead.
    private static readonly HttpClient ModelDownloads = new() { Timeout = Timeout.InfiniteTimeSpan, DefaultRequestHeaders = { { "User-Agent", "AStarDev.PhotoManager" } } };

    // Classification is switched on once CloudSync's terms and the user's tags are copied.
    private static bool HoldsTerms(IServiceProvider provider) => provider.GetRequiredService<IConfiguration>().GetValue(PendingFileClassifier.EnabledKey, false);

    private static MainWindowViewModel ShowingMemoriesOnClick(MainWindowViewModel main)
    {
        main.MemoriesNotification.Clicked += (_, _) => main.ShowMemories();

        return main;
    }

    private static PhotoWorkerViewModel WorkerView<TWorker>(IServiceProvider provider, PhotoWorkerTexts texts)
        where TWorker : PhotoStageWorker
        => new(provider.GetRequiredService<TWorker>(), texts, provider.GetRequiredService<LocalisationService>(), CultureInfo.CurrentCulture, action => Dispatcher.UIThread.Post(action));
}
