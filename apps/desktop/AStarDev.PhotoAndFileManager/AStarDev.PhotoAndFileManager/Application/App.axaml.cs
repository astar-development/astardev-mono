using AStarDev.Desktop.Theming;
using AStarDev.Desktop.WindowPlacement;
using AStarDev.FunctionalParadigm;
using AStarDev.LoggingOTel;
using AStarDev.PhotoAndFileManager.Composition;
using AStarDev.PhotoAndFileManager.Daemon;
using AStarDev.PhotoAndFileManager.Dashboard;
using AStarDev.PhotoAndFileManager.Localisation;
using AStarDev.PhotoAndFileManager.Memories;
using AStarDev.PhotoAndFileManager.Settings;
using AStarDev.PhotoAndFileManager.Tray;
using AStarDev.PhotoAndFileManager.Wallpaper;
using AStarDev.SingleInstance;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>Avalonia application root: composes the services, opens the main window and starts watching the CloudSync link, refreshing the dashboard, rotating the wallpaper and notifying the day's memories.</summary>
public partial class App : Avalonia.Application
{
    /// <summary>Loads the styles declared in <c>App.axaml</c>.</summary>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Builds the host, with logs exported over OTLP to the <c>OpenTelemetry:OtlpEndpoint</c> setting like the CloudSync UI, then claims the single running instance.
    /// A second launch asks the running one to show itself (on the memories with <c>--show memories</c>) and exits; the running instance opens the main window with a tray icon
    /// and starts the CloudSync link check and the dashboard refresh. Other lifetimes get no window.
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
            // The host takes SIGTERM away from the runtime, so close the window when the host stops.
            _ = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() => Dispatcher.UIThread.Post(() => desktop.Shutdown()));
            _ = ClaimThenStartAsync(host, desktop, shutdown.Token);
        }

        base.OnFrameworkInitializationCompleted();
    }

    // The running instance's lock and socket are released when the process ends, so the PrimaryInstance is never disposed.
    private async Task ClaimThenStartAsync(IHost host, IClassicDesktopStyleApplicationLifetime desktop, CancellationToken cancellationToken)
    {
        var showsMemories = MemoriesLaunch.ShowsMemories(desktop.Args ?? []);
        var options = host.Services.GetRequiredService<SingleInstanceOptions>() with { ShowTarget = showsMemories ? MemoriesLaunch.ShowTarget : null };
        var claim = await host.Services.GetRequiredService<ISingleInstanceGuard>().ClaimAsync(options, cancellationToken);
        if (claim is not Primary primary)
        {
            desktop.Shutdown(claim is LockUnavailable ? 1 : 0);
            return;
        }

        var localisation = host.Services.GetRequiredService<LocalisationService>();
        LocalisationHost.Service = localisation;
        _ = host.Services.GetRequiredService<ThemeSwitcher>().Apply(host.Services.GetRequiredService<ThemeSettings>().Theme());
        FollowTheme(host.Services.GetRequiredService<DashboardViewModel>());
        var main = host.Services.GetRequiredService<MainWindowViewModel>();
        if (showsMemories) main.ShowMemories();
        var window = new MainWindow { DataContext = main };
        var tray = AttachTray(window, main, desktop, localisation, host.Services.GetRequiredService<ILogger<AvaloniaTrayHost>>());
        primary.Instance.ActivationRequested += (_, request) => Dispatcher.UIThread.Post(() =>
        {
            if (request.Target == MemoriesLaunch.ShowTarget) main.ShowMemories();
            else tray.Show();
        });
        desktop.MainWindow = window;
        window.Show();
        await StartAsync(host, cancellationToken);
    }

    internal static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder();
        _ = builder.Logging.ConfigureOTelLogging(builder.Configuration, PhotoManagerServiceCollectionExtensions.ServiceName);
        _ = builder.Services.AddPhotoManager();

        return builder.Build();
    }

    // The window opens where it last was. Only the tray's Quit, or a shutdown, ends the app.
    private TrayLifecycle AttachTray(
        Window window, MainWindowViewModel main, IClassicDesktopStyleApplicationLifetime desktop, LocalisationService localisation, ILogger<AvaloniaTrayHost> logger)
    {
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        var placementPath = WindowPlacementMemory.DefaultPath(
            "astardev-photomanager",
            Environment.GetEnvironmentVariable("XDG_STATE_HOME"),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile));
        var tray = KeepInTray(window, main, new AvaloniaTrayHost(window, desktop, placementPath, logger));
        TrayIcon.SetIcons(this, [TrayIconFactory.Create(tray, localisation)]);

        return tray;
    }

    /// <summary>Hides the window to the tray when the user closes it, and shows it again as the tray does whenever the view model asks for it. Call once per window.</summary>
    /// <param name="window">The main window.</param>
    /// <param name="main">The view model that asks for the window, such as when the memories notification is clicked.</param>
    /// <param name="host">The window and lifetime behind the tray.</param>
    /// <returns>The rules of the tray.</returns>
    internal static TrayLifecycle KeepInTray(Window window, MainWindowViewModel main, ITrayHost host)
    {
        var tray = new TrayLifecycle(host);
        window.Closing += (_, args) =>
        {
            if (args.CloseReason == WindowCloseReason.WindowClosing && tray.HandleWindowClosing()) args.Cancel = true;
        };
        main.ShowRequested += (_, _) => tray.Show();

        return tray;
    }

    // Draws the charts in the colours of the light or dark theme, and again whenever the theme changes.
    private void FollowTheme(DashboardViewModel dashboard)
    {
        ChartPalette Current() => ActualThemeVariant == ThemeVariant.Dark ? ChartPalette.Dark : ChartPalette.Light;
        dashboard.Palette = Current();
        ActualThemeVariantChanged += (_, _) => dashboard.Palette = Current();
    }

    private static async Task StartAsync(IHost host, CancellationToken cancellationToken)
    {
        _ = await Try.RunAsync(async token =>
        {
            await host.StartAsync(token);

            return Unit.Instance;
        }, cancellationToken);
        await Task.WhenAll(
            host.Services.GetRequiredService<DaemonLinkViewModel>().RunAsync(cancellationToken),
            host.Services.GetRequiredService<DashboardViewModel>().RunAsync(cancellationToken),
            host.Services.GetRequiredService<WallpaperViewModel>().RunAsync(cancellationToken),
            host.Services.GetRequiredService<MemoriesNotificationViewModel>().RunAsync(cancellationToken),
            host.Services.GetRequiredService<SettingsViewModel>().LoadAsync(cancellationToken));
    }
}
