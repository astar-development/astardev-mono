using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;
using AStarDev.CloudSync.UI.Application;
using AStarDev.CloudSync.UI.Composition;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Tray;
using AStarDev.SingleInstance;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit.Application;

/// <summary>Runs the real <see cref="App"/> in Avalonia's real desktop lifetime, main loop included, on the headless platform.</summary>
public sealed class AppStartupShould : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    private readonly string folder = Directory.CreateTempSubdirectory("startup").FullName;

    private string PlacementPath => Path.Combine(folder, "window-placement.json");

    public void Dispose()
    {
        LocalisationHost.Service = null;
        Directory.Delete(folder, true);
    }

    [Fact]
    public async Task never_show_the_window_when_started_in_the_tray()
    {
        var run = await RunAsync([TrayStart.Option], async app =>
        {
            await Task.Delay(TimeSpan.FromMilliseconds(500), TestContext.Current.CancellationToken);
            app.Tray.Exit();
        });

        run.ShouldBe(new Run(TimesOpened: 0, ExitCode: 0));
    }

    [Fact]
    public async Task show_the_window_at_start_without_the_tray_option()
    {
        var run = await RunAsync([], async app =>
        {
            await UntilAsync(() => app.Window.IsVisible);
            app.Tray.Exit();
        });

        run.ShouldBe(new Run(TimesOpened: 1, ExitCode: 0));
    }

    [Fact]
    public async Task open_the_window_at_its_saved_placement_the_first_time_after_a_start_in_the_tray()
    {
        await SavePlacementAsync();
        (PixelPoint, Size) opened = default;

        _ = await RunAsync([TrayStart.Option], app =>
        {
            app.Tray.OpenDashboard();
            opened = (app.Window.Position, app.Window.ClientSize);
            app.Tray.Exit();

            return Task.CompletedTask;
        });

        opened.ShouldBe((new PixelPoint(120, 90), new Size(900, 600)));
    }

    [Fact]
    public async Task keep_running_in_the_tray_when_the_window_is_closed_after_a_start_in_the_tray()
    {
        var stillRunning = false;

        var run = await RunAsync([TrayStart.Option], async app =>
        {
            app.Tray.OpenDashboard();
            app.Window.Close();
            await Task.Delay(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken);
            stillRunning = !app.Window.IsVisible;
            app.Tray.OpenDashboard();
            app.Window.IsVisible.ShouldBeTrue();
            app.Tray.Exit();
        });

        stillRunning.ShouldBeTrue();
        run.ShouldBe(new Run(TimesOpened: 2, ExitCode: 0));
    }

    [Theory]
    [InlineData(StopWhile.Shown)]
    [InlineData(StopWhile.HiddenToTheTray)]
    [InlineData(StopWhile.NeverShown)]
    public async Task exit_when_the_host_stops(StopWhile stopWhile)
    {
        var run = await RunAsync(stopWhile == StopWhile.NeverShown ? [TrayStart.Option] : [], async app =>
        {
            if (stopWhile != StopWhile.NeverShown) await UntilAsync(() => app.Window.IsVisible);
            if (stopWhile == StopWhile.HiddenToTheTray) app.Window.Close();
            StopHostFromAnotherThread(app);
        });

        run.ShouldBe(new Run(TimesOpened: stopWhile == StopWhile.NeverShown ? 0 : 1, ExitCode: 0));
    }

    [Fact]
    public async Task save_the_placement_of_a_shown_window_when_the_host_stops()
    {
        _ = await RunAsync([], async app =>
        {
            await UntilAsync(() => app.Window.IsVisible);
            app.Window.Position = new(120, 90);
            (app.Window.Width, app.Window.Height) = (900, 600);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            StopHostFromAnotherThread(app);
        });

        (await OpenedAtAsync()).ShouldBe((new PixelPoint(120, 90), new Size(900, 600)));
    }

    // A signal arrives on a thread of its own, not on the UI thread.
    private static void StopHostFromAnotherThread(RunningApp app)
        => _ = Task.Run(app.Host.Services.GetRequiredService<IHostApplicationLifetime>().StopApplication);

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var waited = TimeSpan.Zero; waited < Limit && !condition(); waited += TimeSpan.FromMilliseconds(10)) await Task.Delay(10, TestContext.Current.CancellationToken);

        condition().ShouldBeTrue();
    }

    private Task SavePlacementAsync()
        => HeadlessUi.Run(async () =>
        {
            var shell = PlainShell();
            shell.Show();
            shell.Window!.Position = new(120, 90);
            (shell.Window.Width, shell.Window.Height) = (900, 600);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            shell.Hide();
        });

    private async Task<(PixelPoint, Size)> OpenedAtAsync()
    {
        (PixelPoint, Size) opened = default;
        await HeadlessUi.Run(() =>
        {
            var shell = PlainShell();
            shell.Show();
            opened = (shell.Window!.Position, shell.Window.ClientSize);
            shell.Window.Close();

            return Task.CompletedTask;
        });

        return opened;
    }

    private AvaloniaShell PlainShell()
    {
        var shell = new AvaloniaShell(PlacementPath, NullLogger<AvaloniaShell>.Instance);
        shell.Attach(new Window(), new ClassicDesktopStyleApplicationLifetime());

        return shell;
    }

    /// <summary>Starts the app with <paramref name="args"/>, runs <paramref name="whileRunning"/> inside its main loop and waits until the app ends by itself.</summary>
    private async Task<Run> RunAsync(string[] args, Func<RunningApp, Task> whileRunning)
    {
        Run? run = null;
        Exception? failure = null;
        var timedOut = false;
        await HeadlessUi.Run(() =>
        {
            var host = CreateHost();
            var timesOpened = 0;
            using var opened = Window.WindowOpenedEvent.AddClassHandler<Window>((_, _) => timesOpened++);
            using var lifetime = new ClassicDesktopStyleApplicationLifetime { Args = args };
            TrackWindows(lifetime);
            var app = new App { HostFactory = () => host, ApplicationLifetime = lifetime };
            app.Initialize();
            app.OnFrameworkInitializationCompleted();
            using var limit = DispatcherTimer.RunOnce(() =>
            {
                timedOut = true;
                lifetime.Shutdown(1);
            }, Limit);
            Dispatcher.UIThread.Post(async () =>
            {
                try
                {
                    var shell = host.Services.GetRequiredService<AvaloniaShell>();
                    await UntilAsync(() => shell.Window is not null);
                    await whileRunning(new RunningApp(host, shell.Window!, host.Services.GetRequiredService<TrayLifecycle>()));
                }
                catch (Exception exception)
                {
                    failure = exception;
                    lifetime.Shutdown(1);
                }
            });

            var exitCode = lifetime.Start(args);
            Environment.ExitCode = 0; // The lifetime sets it, and it would become the test run's own.
            run = new Run(timesOpened, exitCode);

            return Task.CompletedTask;
        });

        // Checked here because the lifetime shut the UI thread's dispatcher down, which would hide a failure thrown on it.
        failure.ShouldBeNull();
        timedOut.ShouldBeFalse("The app did not end by itself.");

        return run.ShouldNotBeNull();
    }

    // AppBuilder does this before it initialises the app, so that a shutdown closes the windows opened while it does. The interface is internal, and AppBuilder can set up only one app per process.
    private static void TrackWindows(ClassicDesktopStyleApplicationLifetime lifetime)
        => typeof(ClassicDesktopStyleApplicationLifetime).GetInterface("ISetupApplicationLifetime").ShouldNotBeNull().GetMethod("BeforeAppInit").ShouldNotBeNull().Invoke(lifetime, null);

    private IHost CreateHost()
    {
        var builder = Host.CreateApplicationBuilder();
        builder.Services.AddCloudSyncUi();
        builder.Services.Replace(ServiceDescriptor.Singleton(new AvaloniaShell(PlacementPath, NullLogger<AvaloniaShell>.Instance)));
        builder.Services.Replace(ServiceDescriptor.Singleton(SingleInstanceOptionsFactory.Create(folder, "ui", null)));
        builder.Services.Replace(ServiceDescriptor.Singleton<Func<IIpcClient>>(() => new FakeIpcClient([], available: false)));

        return builder.Build();
    }

    /// <summary>When the host stops in <see cref="exit_when_the_host_stops"/>.</summary>
    public enum StopWhile
    {
        /// <summary>The window is on the screen.</summary>
        Shown,

        /// <summary>The user closed the window to the tray.</summary>
        HiddenToTheTray,

        /// <summary>The app started in the tray and its window was never opened.</summary>
        NeverShown
    }

    private sealed record Run(int TimesOpened, int ExitCode);

    private sealed record RunningApp(IHost Host, Window Window, TrayLifecycle Tray);
}
