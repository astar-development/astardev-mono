using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Classification;
using AStarDev.PhotoAndFileManager.Classification.Requests;
using AStarDev.PhotoAndFileManager.Contracts;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Composition;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using DaemonConnection = AStarDev.WallhavenScraper.CloudSync.DaemonConnection;

namespace AStarDev.WallhavenScraper.TestsIntegration.CloudSync;

/// <summary>
/// The scraper's own queue and sender against the photo and file manager's own request server and store, over real sockets in a temporary folder.
/// A second socket stands in for CloudSync, which the photo and file manager asks for the synced folders.
/// </summary>
public sealed class ScraperTagsShould : IAsyncLifetime
{
    private readonly DirectoryInfo folder = Directory.CreateTempSubdirectory("scraper-tags-");
    private readonly string photoManagerSocket;
    private readonly string cloudSyncSocket;
    private readonly string pictures;
    private readonly ServiceProvider scraper;
    private readonly PhotoDatabase photos;
    private readonly TagRequestServer photoManager;
    private readonly IIpcServer cloudSync;

    public ScraperTagsShould()
    {
        photoManagerSocket = Path.Combine(folder.FullName, "photos.sock");
        cloudSyncSocket = Path.Combine(folder.FullName, "daemon.sock");
        pictures = folder.CreateSubdirectory("Pictures").FullName;

        // The app's own registrations, so tags sent to the wrong socket fail here.
        scraper = new ServiceCollection()
            .AddSingleton<IConfiguration>(new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { [PhotoManagerSocket.PathKey] = photoManagerSocket, [DaemonConnection.SocketPathKey] = cloudSyncSocket })
                .Build())
            .AddWallhavenScraper(Path.Combine(folder.FullName, "scraper.db"))
            .BuildServiceProvider();

        photos = new PhotoDatabase(Path.Combine(folder.FullName, "photos.db"));
        var ready = new ClassificationReady();
        ready.Set();
        var folders = new SyncedFolders(() => UnixSocketIpc.CreateClient(cloudSyncSocket));
        photoManager = new TagRequestServer(
            new TagRequestHandler(new ClassificationStore(photos), folders, NullLogger<TagRequestHandler>.Instance), NullLogger<TagRequestServer>.Instance, photoManagerSocket, ready);

        cloudSync = UnixSocketIpc.CreateServer(cloudSyncSocket);
        var job = new SyncJobView(Guid.NewGuid(), Guid.NewGuid(), "Ada", folder.FullName, default);
        Answer<GetDaemonStatus, DaemonStatusView>(new DaemonStatusView(DaemonState.Running, "test", DateTimeOffset.UnixEpoch));
        Answer<ListImageFiles, ImageFilePage>(new ImageFilePage([], [], null, 0, false));
        Answer<GetSyncJobs, SyncJobsView>(new SyncJobsView([job]));
        Answer<GetSyncScopes, SyncScopesView>(new SyncScopesView([new SyncScopeView("1") { Path = "Pictures" }], []));
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private ScrapeStore Queue => scraper.GetRequiredService<ScrapeStore>();

    public async ValueTask InitializeAsync()
    {
        _ = (await scraper.GetRequiredService<ScraperDatabase>().MigrateAsync(Token)).ShouldBeOfType<Ok<Unit, ScraperError>>();
        _ = (await photos.MigrateAsync(Token)).ShouldBeOfType<Ok<Unit, string>>();
        _ = (await cloudSync.StartAsync(Token)).ShouldBeOfType<Ok<Unit, IpcError>>();
    }

    [Fact]
    public async Task WaitWhileThePhotoManagerIsClosedAndBeSentOnceItRuns()
    {
        var path = await DownloadAsync(pictures, "beach.jpg");
        await IndexAsync(path);

        await SendAsync();
        (await QueuedAsync()).ShouldBe([path]);

        await StartPhotoManagerAsync();
        await SendAsync();

        (await QueuedAsync()).ShouldBeEmpty();
        (await StoredTagsAsync()).ShouldBe([(path, "jane doe", "Models")]);
    }

    [Fact]
    public async Task WaitUntilThePhotoManagerKnowsTheFile()
    {
        var path = await DownloadAsync(pictures, "new.jpg");
        await StartPhotoManagerAsync();

        await SendAsync();
        (await QueuedAsync()).ShouldBe([path]);

        await IndexAsync(path);
        await SendAsync();

        (await QueuedAsync()).ShouldBeEmpty();
        (await StoredTagsAsync()).ShouldBe([(path, "jane doe", "Models")]);
    }

    [Fact]
    public async Task BeDroppedForAFileOutsideEverySyncedFolder()
    {
        _ = await DownloadAsync(folder.CreateSubdirectory("Elsewhere").FullName, "outside.jpg");
        await StartPhotoManagerAsync();

        await SendAsync();

        (await QueuedAsync()).ShouldBeEmpty();
        (await StoredTagsAsync()).ShouldBeEmpty();
    }

    public async ValueTask DisposeAsync()
    {
        await photoManager.StopAsync(CancellationToken.None);
        photoManager.Dispose();
        await cloudSync.DisposeAsync();
        await scraper.DisposeAsync();
        SqliteConnection.ClearAllPools();
        folder.Delete(true);
    }

    private void Answer<TQuery, TResult>(TResult answer) where TQuery : IQuery<TResult>
        => cloudSync.MapQuery<TQuery, TResult>((_, _) => Task.FromResult<Result<TResult, IpcError>>(new Ok<TResult, IpcError>(answer)));

    private async Task StartPhotoManagerAsync()
    {
        await photoManager.StartAsync(Token);
        // It starts listening in the background.
        await using var client = UnixSocketIpc.CreateClient(photoManagerSocket);
        for (var attempt = 0; await client.ConnectAsync(Token) is Fail<Unit, IpcError>; attempt++)
        {
            attempt.ShouldBeLessThan(500);
            await Task.Delay(10, Token);
        }
    }

    private Task SendAsync() => scraper.GetRequiredService<PendingTagSender>().SendAsync(Token);

    /// <summary>Saves a file and queues its tag, as a download does.</summary>
    private async Task<string> DownloadAsync(string directory, string name)
    {
        var path = Path.Combine(directory, name);
        await File.WriteAllTextAsync(path, string.Empty, Token);
        _ = (await Queue.RecordDownloadedAsync(new WallpaperId(name), [new PendingTag(path, "Jane Doe", "Models")], Token)).ShouldBeOfType<Ok<Unit, ScraperError>>();

        return path;
    }

    private async Task IndexAsync(string path)
    {
        await using var context = photos.CreateContext();
        _ = context.Photos.Add(new Photo { ItemId = Guid.NewGuid(), AccountName = "Ada", RelativePath = Path.GetRelativePath(folder.FullName, path), LocalPath = path });
        _ = await context.SaveChangesAsync(Token);
    }

    private async Task<List<string>> QueuedAsync()
        => [.. (await Queue.LoadPendingTagsAsync(Token)).ShouldBeOfType<Ok<IReadOnlyList<PendingTag>, ScraperError>>().Value.Select(tag => tag.LocalPath)];

    private async Task<List<(string Path, string Text, string Category)>> StoredTagsAsync()
    {
        await using var context = photos.CreateContext();
        var rows = await (from tag in context.FileTags
                          join file in context.Photos on tag.ItemId equals file.ItemId
                          join term in context.Terms on tag.TermId equals term.Id
                          join category in context.Categories on term.CategoryId equals category.Id
                          select new { file.LocalPath, term.Text, category.Name }).ToListAsync(Token);

        return rows.ConvertAll(row => (row.LocalPath!, row.Text, row.Name));
    }
}
