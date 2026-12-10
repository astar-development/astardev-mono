using Aspire.Hosting;
using Aspire.Hosting.Testing;
using Microsoft.Playwright;

namespace AStarDev.CloudSync.Web.TestsIntegration;

/// <summary>
/// Starts the AppHost once per collection on the fake provider, with its own socket and databases in a fresh temp folder, and without the desktop apps.
/// The folder is deleted on dispose.
/// </summary>
public class WebsiteFixture : IAsyncLifetime
{
    private static readonly TimeSpan StartTimeout = TimeSpan.FromMinutes(5);
    private readonly string runDirectory = Path.Combine(Path.GetTempPath(), $"cloudsync-web-tests-{Guid.NewGuid():N}");
    private DistributedApplication? app;
    private IPlaywright? playwright;
    private IBrowser? browser;

    internal Uri BaseAddress { get; private set; } = null!;

    /// <summary>Guards the paths, then starts the AppHost and a headless Chromium.</summary>
    public async ValueTask InitializeAsync()
    {
        var databasePath = Path.Combine(runDirectory, "cloudsync.db");
        var telemetryDatabasePath = Path.Combine(runDirectory, "telemetry.db");
        var socketPath = Path.Combine(runDirectory, "daemon.sock");
        IsolatedPaths.Ensure(databasePath, telemetryDatabasePath, socketPath);
        Directory.CreateDirectory(runDirectory);

        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
            timeout.CancelAfter(StartTimeout);
            var builder = await DistributedApplicationTestingBuilder.CreateAsync<Projects.AStarDev_AppHost>(
                [
                    $"Ipc:SocketPath={socketPath}",
                    $"Database:Path={databasePath}",
                    $"Telemetry:Database:Path={telemetryDatabasePath}",
                    "CloudSync:Provider=Fake",
                    "CloudSync:FakeTreeSize=50",
                    "CloudSync:SkipDesktopApps=true"
                ],
                timeout.Token);
            app = await builder.BuildAsync(timeout.Token);
            await app.StartAsync(timeout.Token);
            await app.ResourceNotifications.WaitForResourceHealthyAsync("CloudSyncWeb", timeout.Token);
            BaseAddress = app.GetEndpoint("CloudSyncWeb", "http");

            playwright = await Playwright.CreateAsync();
            browser = await playwright.Chromium.LaunchAsync(new BrowserTypeLaunchOptions { Headless = true });
        }
        catch
        {
            await DisposeAsync();
            throw;
        }
    }

    /// <summary>Opens a page in a new browser context, so no test sees another's state.</summary>
    internal async Task<IPage> NewPageAsync() => await (await browser!.NewContextAsync()).NewPageAsync();

    /// <summary>Stops the browser and the AppHost, then deletes the run folder.</summary>
    public async ValueTask DisposeAsync()
    {
        if (browser is not null)
        {
            await browser.CloseAsync();
        }

        playwright?.Dispose();
        if (app is not null)
        {
            await app.DisposeAsync();
        }

        if (Directory.Exists(runDirectory))
        {
            Directory.Delete(runDirectory, recursive: true);
        }
    }
}

[CollectionDefinition("Website collection")]
public class WebsiteCollection : ICollectionFixture<WebsiteFixture> { }
