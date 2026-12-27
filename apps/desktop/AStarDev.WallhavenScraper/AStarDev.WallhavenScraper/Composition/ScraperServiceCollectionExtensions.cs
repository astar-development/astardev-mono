using AStarDev.SingleInstance;
using System.Globalization;
using AStarDev.CloudSync.IPC;
using AStarDev.PhotoAndFileManager.Contracts;
using AStarDev.WallhavenScraper.Application;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using AStarDev.WallhavenScraper.TagFlags;
using Avalonia.Threading;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.WallhavenScraper.Composition;

/// <summary>The scraper's service graph in one place, so the application and the tests compose the same services.</summary>
internal static class ScraperServiceCollectionExtensions
{
    /// <summary>The <c>service.name</c> the scraper's telemetry is reported under.</summary>
    public const string ServiceName = "astardev-wallhaven-scraper";

    /// <summary>The file name stem of the single-instance lock and hand-off socket.</summary>
    public const string InstanceName = "wallhaven-scraper";

    /// <summary>Where the single-instance lock and socket live: <c>$XDG_RUNTIME_DIR/astardev</c>, else a per-user folder under the temp folder.</summary>
    /// <param name="xdgRuntimeDir">The <c>XDG_RUNTIME_DIR</c> value.</param>
    public static string InstanceFolder(string? xdgRuntimeDir)
        => Path.Combine(string.IsNullOrWhiteSpace(xdgRuntimeDir) ? Path.Combine(Path.GetTempPath(), Environment.UserName) : xdgRuntimeDir, "astardev");

    /// <summary>
    /// Registers the database at <paramref name="databasePath"/>, the localised texts for the current UI culture, the settings editor, the tag flag editor, the
    /// Hot, Top and Categories scrapes with their Wallhaven client: API key on <c>/api/</c> requests only, at most 40 API requests a minute, 429 retries and 2-3 s pacing,
    /// the CloudSync link over the Daemon's IPC socket (<c>Ipc:SocketPath</c>, else the CloudSync UI's default), the tag queue's sender over the photo and file manager's socket (see <see cref="PhotoManagerSocket"/>),
    /// and the main window's navigation rail over those pages, with the UI preferences file beside the database.
    /// </summary>
    /// <example>
    /// <code>
    /// builder.Services.AddWallhavenScraper(ScraperDatabase.DefaultPath());
    /// </code>
    /// </example>
    public static IServiceCollection AddWallhavenScraper(this IServiceCollection services, string databasePath) =>
        services
            .AddSingleton(new ScraperDatabase(databasePath))
            .AddSingleInstance()
            .AddSingleton(_ => SingleInstanceOptionsFactory.Create(InstanceFolder(Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR")), InstanceName, null))
            .AddSingleton<IScraperStore, ScraperStore>()
            .AddSingleton<ScrapeStore>()
            .AddSingleton<IScrapeStore>(provider => provider.GetRequiredService<ScrapeStore>())
            .AddSingleton<IPendingTagStore>(provider => provider.GetRequiredService<ScrapeStore>())
            .AddSingleton(_ => LocalisationService.Load(typeof(ScraperServiceCollectionExtensions).Assembly, CultureInfo.CurrentUICulture.Name))
            .AddSingleton<SettingsViewModel>()
            .AddSingleton<TagFlagEditorViewModel>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(WallhavenRateLimitingHandler.CreateLimiter())
            .AddSingleton<RateLimitStatus>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<RateLimitViewModel>(provider, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton(ScrapePacing.Default)
            .AddTransient<WallhavenApiKeyHandler>()
            .AddTransient<WallhavenRateLimitingHandler>()
            // shortcut: the singleton scrape keeps one typed client for the app's life, so its handlers never rotate; fine for a desktop app.
            .AddSingleton<WallpaperIngestion>()
            .AddSingleton<CategoryScrape>()
            .AddSingleton<HotAndTopScrape>()
            .AddSingleton<SearchOrchestrator>()
            .AddSingleton<IThumbnailLoader, ThumbnailLoader>()
            .AddSingleton<ScrapeViewModel>()
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<UiPreferences>(provider, Path.Combine(Path.GetDirectoryName(Path.GetFullPath(databasePath))!, UiPreferences.FileName)))
            .AddSingleton<Func<IIpcClient>>(provider =>
            {
                var socketPath = DaemonConnection.SocketPath(provider.GetRequiredService<IConfiguration>(), Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"));

                return () => UnixSocketIpc.CreateClient(socketPath);
            })
            .AddSingleton<SaveRootCheck>()
            // The registered client factory reaches CloudSync only; the photo and file manager's is given to its one user and never registered.
            .AddSingleton(provider =>
            {
                var socketPath = PhotoManagerSocket.PathFor(provider.GetRequiredService<IConfiguration>()[PhotoManagerSocket.PathKey], Environment.GetEnvironmentVariable("XDG_RUNTIME_DIR"));

                return ActivatorUtilities.CreateInstance<PendingTagSender>(provider, (Func<IIpcClient>)(() => UnixSocketIpc.CreateClient(socketPath)));
            })
            .AddSingleton(provider => ActivatorUtilities.CreateInstance<CloudSyncViewModel>(provider, (Action<Action>)(action => Dispatcher.UIThread.Post(action))))
            .AddSingleton<MainWindowViewModel>()
            .AddHttpClient<WallhavenClient>(client => client.Timeout = WallhavenClient.Timeout)
            .AddHttpMessageHandler<WallhavenApiKeyHandler>()
            .AddHttpMessageHandler<WallhavenRateLimitingHandler>()
            .Services;
}
