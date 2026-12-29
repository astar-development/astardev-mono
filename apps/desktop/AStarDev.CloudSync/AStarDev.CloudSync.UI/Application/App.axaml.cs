using AStarDev.CloudSync.Errors;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Home;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Theming;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Diagnostics;
using AStarDev.CloudSync.UI.Home;
using AStarDev.CloudSync.UI.Home.Views;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Notifications;
using AStarDev.CloudSync.Presentation.Settings;
using AStarDev.CloudSync.UI.Tray;
using AStarDev.FunctionalParadigm;
using AStarDev.SingleInstance;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.UI.Application;

/// <summary>Avalonia application root: loads <c>App.axaml</c>, starts the daemon connection and opens the main window when run as a desktop app, or keeps it hidden in the tray when started with <c>--tray</c>.</summary>
public partial class App : Avalonia.Application
{
    private const string DefaultTheme = "Dark";

    /// <summary>Builds the app's services. Tests swap it to keep the app away from the user's files and daemon.</summary>
    internal Func<IHost> HostFactory { get; init; } = CreateHost;

    /// <summary>Loads the styles and resources declared in <c>App.axaml</c>.</summary>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>
    /// Claims the single running instance first. The running instance starts the <see cref="ConnectionViewModel"/> retry loop against the daemon socket and opens the <see cref="MainWindow"/> bound to it;
    /// a second launch asks it to show its window and exits, and a launch that cannot enforce a single instance exits with a failure code.
    /// The loop is cancelled when the desktop lifetime exits, which it also does when the host stops, as on SIGTERM. Other lifetimes get no window and no connection.
    /// A cancellation that reaches the UI thread unhandled is dropped instead of ending the process; any other exception is left as it was.
    /// Telemetry starts before the first connection attempt and is flushed on exit; when it cannot start the UI still connects, just without exporting.
    /// </summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            RegisterUnhandledExceptionHandler();
            StartDesktop(desktop);
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void RegisterUnhandledExceptionHandler()
    {
        Dispatcher.UIThread.UnhandledException += (_, args) =>
        {
            if (CancellationGuard.Swallows(args.Exception)) args.Handled = true;
        };
    }

    private void StartDesktop(IClassicDesktopStyleApplicationLifetime desktop)
    {
        var host = HostFactory();
        var shutdown = new CancellationTokenSource();
        desktop.Exit += (_, _) =>
        {
            shutdown.Cancel();
            host.Dispose();
        };
        // The host takes SIGTERM and Ctrl+C away from the runtime, so end the main loop when the host stops.
        _ = host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStopping.Register(() => Dispatcher.UIThread.Post(() => desktop.Shutdown()));
        _ = ClaimAsync(host, desktop, shutdown.Token);
    }

    private static IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();

        return builder.Build();
    }

    private async Task ClaimAsync(IHost host, IClassicDesktopStyleApplicationLifetime desktop, CancellationToken cancellationToken)
    {
        var claim = await host.Services.GetRequiredService<ISingleInstanceGuard>().ClaimAsync(host.Services.GetRequiredService<SingleInstanceOptions>(), cancellationToken);
        _ = InstanceStartup.ExitCodeFor(claim).Match(code => ExitWith(desktop, code), () => StartRunningInstance(host, desktop, claim, cancellationToken));
    }

    private static Unit ExitWith(IClassicDesktopStyleApplicationLifetime desktop, int exitCode)
    {
        desktop.Shutdown(exitCode);

        return Unit.Instance;
    }

    private Unit StartRunningInstance(IHost host, IClassicDesktopStyleApplicationLifetime desktop, InstanceClaim claim, CancellationToken cancellationToken)
    {
        if (claim is not Primary primary)
            return Unit.Instance;

        host.Services.GetRequiredService<InstanceHold>().Keep(primary.Instance);
        var localisation = ConfigurePrimaryUi(host, cancellationToken);
        AttachMainWindow(host, desktop, primary, localisation);

        return Unit.Instance;
    }

    private static ILocalisationService ConfigurePrimaryUi(IHost host, CancellationToken cancellationToken)
    {
        var localisation = host.Services.GetRequiredService<ILocalisationService>();
        LocalisationHost.Service = localisation;
        var connection = host.Services.GetRequiredService<ConnectionViewModel>();
        _ = host.Services.GetRequiredService<RefreshCoordinator>();
        ApplyTheme(host);
        _ = host.Services.GetRequiredService<SettingsStartup>();
        _ = RunAsync(host, connection, cancellationToken);

        return localisation;
    }

    private static void ApplyTheme(IHost host)
    {
        if (host.Services.GetRequiredService<IThemeService>().Apply(DefaultTheme) is Fail<Unit, ThemeError> themeFailure)
            UiLog.ThemeFailed(host.Services.GetRequiredService<ILogger<App>>(), DefaultTheme, themeFailure.Error.Value.GetType().Name, ErrorInfo.CodeOf(themeFailure.Error.Value));
    }

    private void AttachMainWindow(IHost host, IClassicDesktopStyleApplicationLifetime desktop, Primary primary, ILocalisationService localisation)
    {
        var window = new MainWindow { DataContext = host.Services.GetRequiredService<MainViewModel>() };
        var tray = host.Services.GetRequiredService<TrayLifecycle>();
        _ = host.Services.GetRequiredService<TrayConflictBadge>();
        _ = host.Services.GetRequiredService<TraySyncPause>();
        _ = host.Services.GetRequiredService<DaemonNotificationBridge>();
        var shell = host.Services.GetRequiredService<AvaloniaShell>();
        shell.Attach(window, desktop);
        primary.Instance.ActivationRequested += (_, _) => Dispatcher.UIThread.Post(shell.Show);
        window.Closing += (_, args) =>
        {
            if (args.CloseReason == WindowCloseReason.WindowClosing && tray.HandleWindowClosing()) args.Cancel = true;
        };
        TrayIcon.SetIcons(this, [TrayIconFactory.Create(tray, localisation)]);
        // A window hidden in the tray must not end the client; only the tray's exit, or a shutdown, does.
        desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;
        // The lifetime shows its main window when it starts, so it gets none when the client starts in the tray.
        if (TrayStart.Hidden(desktop.Args ?? [])) return;

        desktop.MainWindow = window;
        shell.Show();
    }

    private static async Task RunAsync(IHost host, ConnectionViewModel connection, CancellationToken cancellationToken)
    {
        _ = await Try.RunAsync(async token =>
        {
            await host.StartAsync(token);
            return Unit.Instance;
        }, cancellationToken);

        await connection.RunAsync(cancellationToken);
    }
}
