using AStarDev.Desktop.WindowPlacement;
using AStarDev.FunctionalParadigm;
using AStarDev.LoggingOTel;
using AStarDev.SingleInstance;
using AStarDev.WallhavenScraper.CloudSync;
using AStarDev.WallhavenScraper.Composition;
using AStarDev.WallhavenScraper.Configuration;
using AStarDev.WallhavenScraper.Database;
using AStarDev.WallhavenScraper.Localisation;
using AStarDev.WallhavenScraper.Scraping;
using AStarDev.WallhavenScraper.Settings;
using AStarDev.WallhavenScraper.Tray;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>Avalonia application root: composes the services, migrates the database and opens the settings window.</summary>
public partial class App : Avalonia.Application
{
    /// <summary>Loads the styles declared in <c>App.axaml</c>.</summary>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Builds the host, with logs exported over OTLP to the <c>OpenTelemetry:OtlpEndpoint</c> setting like the CloudSync UI, claims the single running instance
    /// (a second launch shows the running one and exits), opens the main window with a tray icon that it hides to on close, makes the accent follow the latest wallpaper,
    /// then migrates the database, loads the settings into it and starts the CloudSync link. Other lifetimes get no window.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var host = CreateHost();
            var shutdown = new CancellationTokenSource();
            desktop.Exit += (_, _) =>
            {
                shutdown.Cancel();
                host.Dispose();
            };
            // The host takes SIGTERM (an Aspire stop) away from the runtime, so close the window when the host stops.
            _ = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() => Dispatcher.UIThread.Post(() => desktop.Shutdown()));
            _ = ClaimThenStartAsync(host, desktop, shutdown.Token);
        }

        base.OnFrameworkInitializationCompleted();
    }

    // The running instance's lock and socket are released when the process ends, so the PrimaryInstance is never disposed.
    private async Task ClaimThenStartAsync(IHost host, IClassicDesktopStyleApplicationLifetime desktop, CancellationToken cancellationToken)
    {
        var claim = await host.Services.GetRequiredService<ISingleInstanceGuard>().ClaimAsync(host.Services.GetRequiredService<SingleInstanceOptions>(), cancellationToken);
        if (claim is not Primary primary)
        {
            desktop.Shutdown(claim is LockUnavailable ? 1 : 0);
            return;
        }

        LocalisationHost.Service = host.Services.GetRequiredService<LocalisationService>();
        var settings = host.Services.GetRequiredService<SettingsViewModel>();
        var window = CreateWindow(host.Services);
        // Hiding the window to the tray must not end the app; Quit (or a host stop) calls Shutdown.
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var tray = new TrayLifecycle(window.Hide, () =>
        {
            window.Show();
            if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
            window.Activate();
        }, () => desktop.Shutdown());
        window.Closing += (_, args) =>
        {
            if (args.CloseReason == WindowCloseReason.WindowClosing && tray.HandleWindowClosing()) args.Cancel = true;
        };
        TrayIcon.SetIcons(this, [TrayIconFactory.Create(tray, LocalisationHost.Service)]);
        desktop.MainWindow = window;
        var scrape = host.Services.GetRequiredService<ScrapeViewModel>();
        scrape.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ScrapeViewModel.Accent)) AccentColour.Apply(Resources, scrape.Accent);
        };
        primary.Instance.ActivationRequested += (_, _) => Dispatcher.UIThread.Post(tray.Show);
        window.Show();
        await StartAsync(host, settings, cancellationToken);
    }

    /// <summary>The main window, set to open where it last was: its placement is kept in <paramref name="placementPath"/>, else in the scraper's state folder.</summary>
    internal static MainWindow CreateWindow(IServiceProvider services, string? placementPath = null)
    {
        var window = new MainWindow { DataContext = services.GetRequiredService<MainWindowViewModel>() };
        var path = placementPath ?? WindowPlacementMemory.DefaultPath(ScraperDatabase.ApplicationName, Environment.GetEnvironmentVariable("XDG_STATE_HOME"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        WindowPlacementMemory.Attach(window, path, services.GetRequiredService<ILogger<App>>());

        return window;
    }

    internal static IHost CreateHost(string? databasePath = null)
    {
        var builder = Host.CreateApplicationBuilder();
        _ = builder.Logging.ConfigureOTelLogging(builder.Configuration, ScraperServiceCollectionExtensions.ServiceName);
        _ = builder.Services.AddWallhavenScraper(databasePath ?? ScraperDatabase.DefaultPath());

        return builder.Build();
    }

    private static async Task StartAsync(IHost host, SettingsViewModel settings, CancellationToken cancellationToken)
    {
        _ = await Try.RunAsync(async token =>
        {
            await host.StartAsync(token);

            return Unit.Instance;
        }, cancellationToken);
        if (await host.Services.GetRequiredService<ScraperDatabase>().MigrateAsync(cancellationToken) is Fail<Unit, ScraperError> failure)
        {
            settings.ReportStartupFailure(failure.Error);
            return;
        }

        await settings.LoadAsync(cancellationToken);
        await host.Services.GetRequiredService<CloudSyncViewModel>().RunAsync(cancellationToken);
    }
}
