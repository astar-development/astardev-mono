using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Composition;

public sealed class PhotoManagerCompositionShould
{
    [Fact]
    public void resolve_the_main_window_view_model_with_its_daemon_link_dashboard_photo_index_and_duplicate_review()
    {
        using var host = App.CreateHost();

        var main = host.Services.GetRequiredService<MainWindowViewModel>();

        main.Daemon.ShouldBeSameAs(host.Services.GetRequiredService<DaemonLinkViewModel>());
        main.Dashboard.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Dashboard.DashboardViewModel>());
        main.PhotoIndex.ShouldBeSameAs(host.Services.GetRequiredService<PhotoIndexViewModel>());
        main.PhotoMetadata.ShouldBeSameAs(host.Services.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Metadata));
        main.PerceptualHashes.ShouldBeSameAs(host.Services.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.PerceptualHashes));
        main.Photos.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Photos.PhotoGridViewModel>());
        main.Duplicates.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Duplicates.DuplicateReviewViewModel>());
        main.Cleanup.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Cleanup.CleanupReviewViewModel>());
        main.Events.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Events.EventsViewModel>());
        main.Albums.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Albums.AlbumsViewModel>());
        main.Storage.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Storage.StorageReportViewModel>());
        host.Services.GetServices<Microsoft.Extensions.Hosting.IHostedService>().OfType<AStarDev.PhotoAndFileManager.Events.EventFinder>().ShouldHaveSingleItem();
        main.Memories.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Memories.MemoriesViewModel>());
        main.Wallpaper.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Wallpaper.WallpaperViewModel>());
        main.ClipEmbeddings.ShouldBeSameAs(host.Services.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.ClipEmbeddings));
        main.Faces.ShouldBeSameAs(host.Services.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Faces));
        main.Quality.ShouldBeSameAs(host.Services.GetRequiredKeyedService<PhotoWorkerViewModel>(PhotoWorkerTexts.Quality));
        main.People.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.People.PeopleViewModel>());
        main.Tags.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Tags.TagReviewViewModel>());
        main.Settings.ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Settings.SettingsViewModel>());
    }

    [Fact]
    public void keep_the_ai_models_beside_the_photo_index_and_run_them_on_a_quarter_of_the_processors()
    {
        using var host = App.CreateHost();

        host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Ai.ModelStore>().Folder.ShouldEndWith(Path.Combine("astardev-photomanager", "models"));
        host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Ai.InferenceHost>().Threads.ShouldBe(AStarDev.PhotoAndFileManager.Ai.InferenceHost.DefaultThreads);
        var hosted = host.Services.GetServices<IHostedService>().ToList();
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Ai.ClipEmbeddingWorker>()));
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Ai.FaceWorker>()));
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Tags.PhotoTagger>()));
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.People.FaceGrouper>()));
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.People.PersonTagSender>()));
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Cleanup.PhotoQualityWorker>()));
        hosted.ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Cleanup.ScreenshotFinder>()));
    }

    [Fact]
    public void resolve_classification()
    {
        using var host = App.CreateHost();

        _ = host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Classification.Transfer.ClassificationTransfer>();
        _ = host.Services.GetRequiredService<PhotoIndexSync>();
        host.Services.GetServices<IHostedService>().OfType<AStarDev.PhotoAndFileManager.Classification.ClassificationStartup>().ShouldHaveSingleItem();
    }

    [Fact]
    public void answer_searches_and_statistics_itself()
    {
        using var host = App.CreateHost();

        _ = host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Search.IFileSearch>().ShouldBeOfType<AStarDev.PhotoAndFileManager.Search.IndexFileSearch>();
        _ = host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Dashboard.IFileStatistics>().ShouldBeOfType<AStarDev.PhotoAndFileManager.Dashboard.IndexFileStatistics>();
    }

    [Fact]
    public void listen_for_tag_requests_on_its_own_socket()
    {
        using var host = App.CreateHost();
        host.Services.GetRequiredService<Microsoft.Extensions.Configuration.IConfiguration>()["PhotoManager:SocketPath"] = "/run/test/photos.sock";

        host.Services.GetServices<IHostedService>().OfType<AStarDev.PhotoAndFileManager.Classification.Requests.TagRequestServer>().ShouldHaveSingleItem().SocketPath.ShouldBe("/run/test/photos.sock");
        AStarDev.PhotoAndFileManager.Contracts.PhotoManagerSocket.PathFor(null, "/run/user/1000").ShouldBe("/run/user/1000/astardev-photomanager/photomanager.sock");
        AStarDev.PhotoAndFileManager.Contracts.PhotoManagerSocket.PathFor("", " ").ShouldBe(Path.Combine(Path.GetTempPath(), Environment.UserName, "astardev-photomanager", "photomanager.sock"));
    }

    [Fact]
    public void claim_its_own_single_instance_lock_under_the_users_runtime_folder()
    {
        using var host = App.CreateHost();

        host.Services.GetRequiredService<AStarDev.SingleInstance.ISingleInstanceGuard>().ShouldNotBeNull();
        host.Services.GetRequiredService<AStarDev.SingleInstance.SingleInstanceOptions>().Name.ShouldBe("photomanager");
        AStarDev.PhotoAndFileManager.Composition.PhotoManagerServiceCollectionExtensions.InstanceFolder("/run/user/1000").ShouldBe("/run/user/1000/astardev");
    }

    [Fact]
    public void keep_its_telemetry_service_name()
        => AStarDev.PhotoAndFileManager.Composition.PhotoManagerServiceCollectionExtensions.ServiceName.ShouldBe("astardev-photo-manager");

    [Fact]
    public void keep_the_wallpaper_copies_beside_the_photo_index()
    {
        using var host = App.CreateHost();

        host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Wallpaper.WallpaperChanger>().Folder.ShouldEndWith(Path.Combine("astardev-photomanager", "wallpaper"));
    }

    [Fact]
    public void open_on_memories_and_go_back_to_them_when_asked()
    {
        using var host = App.CreateHost();
        var main = host.Services.GetRequiredService<MainWindowViewModel>();
        var opened = (main.SelectedDestination.Area, main.SelectedHomeTab);

        main.SelectedDestination = main.Destinations.Single(destination => destination.Area == MainWindowArea.Review);
        main.ShowMemories();

        (opened, main.SelectedDestination.Area, main.SelectedHomeTab).ShouldBe(
            ((MainWindowArea.Home, MainWindowViewModel.HomeMemoriesTab), MainWindowArea.Home, MainWindowViewModel.HomeMemoriesTab));
    }

    [Fact]
    public void offer_six_grouped_navigation_destinations()
    {
        using var host = App.CreateHost();
        var main = host.Services.GetRequiredService<MainWindowViewModel>();

        main.Destinations.Select(destination => destination.Area).ShouldBe([
            MainWindowArea.Home,
            MainWindowArea.Browse,
            MainWindowArea.Organise,
            MainWindowArea.Review,
            MainWindowArea.Personalise,
            MainWindowArea.System
        ]);
        main.Destinations.ShouldAllBe(destination => !string.IsNullOrWhiteSpace(destination.Title) && !string.IsNullOrWhiteSpace(destination.Glyph));
    }

    [Fact]
    public void open_indexing_details_from_the_compact_status_action()
    {
        using var host = App.CreateHost();
        var main = host.Services.GetRequiredService<MainWindowViewModel>();

        main.ShowIndexingCommand.Execute(null);

        (main.SelectedDestination.Area, main.SelectedSystemTab).ShouldBe((MainWindowArea.System, MainWindowViewModel.SystemIndexingTab));
    }

    [Fact]
    public void run_the_photo_index_sync_in_the_background_on_its_own_database()
    {
        using var host = App.CreateHost();

        host.Services.GetServices<IHostedService>().ShouldContain(service => ReferenceEquals(service, host.Services.GetRequiredService<PhotoIndexSync>()));
        host.Services.GetRequiredService<PhotoDatabase>().Path.ShouldEndWith(Path.Combine("astardev-photomanager", "photos.db"));
    }

    [Fact]
    public void read_photo_metadata_in_the_background_on_one_thread_by_default()
    {
        using var host = App.CreateHost();

        var worker = host.Services.GetRequiredService<PhotoMetadataWorker>();

        host.Services.GetServices<IHostedService>().ShouldContain(service => ReferenceEquals(service, worker));
        worker.Threads.ShouldBe(1);
    }

    [Fact]
    public void hash_photos_in_the_background_on_one_thread_by_default()
    {
        using var host = App.CreateHost();

        var worker = host.Services.GetRequiredService<PerceptualHashWorker>();

        host.Services.GetServices<IHostedService>().ShouldContain(service => ReferenceEquals(service, worker));
        worker.Threads.ShouldBe(1);
    }

    [Fact]
    public void refresh_similar_photos_in_the_background_after_hashing()
    {
        using var host = App.CreateHost();

        host.Services.GetServices<IHostedService>().ShouldContain(service => service is AStarDev.PhotoAndFileManager.Duplicates.SimilarPhotosRefresher);
        host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Duplicates.SimilarPhotos>().ShouldNotBeNull();
    }

    [Fact]
    public void resolve_one_memory_picker_for_the_memories_view_and_the_wallpaper()
    {
        using var host = App.CreateHost();

        host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Memories.MemoryPicker>().ShouldBeSameAs(host.Services.GetRequiredService<AStarDev.PhotoAndFileManager.Memories.MemoryPicker>());
    }
}
