using AStarDev.PhotoAndFileManager.Application;
using AStarDev.PhotoAndFileManager.Composition;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;
using AStarDev.PhotoAndFileManager.Tray;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.TestsUnit.Application;

/// <summary>What the main window does when the memories are asked for, as a click on the memories notification does.</summary>
public sealed class MainWindowShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();
    private readonly string folder = Directory.CreateTempSubdirectory("mainwindow").FullName;

    public void Dispose()
    {
        temporary.Dispose();
        Directory.Delete(folder, true);
    }

    [Fact]
    public Task show_the_memories_when_it_was_hidden_in_the_tray()
        => RunAsync((main, window, _) =>
        {
            main.SelectedDestination = main.Destinations.Single(destination => destination.Area == MainWindowArea.Review);
            window.Close();
            window.IsVisible.ShouldBeFalse();

            main.ShowMemories();

            (window.IsVisible, main.SelectedDestination.Area, main.SelectedHomeTab).ShouldBe((true, MainWindowArea.Home, MainWindowViewModel.HomeMemoriesTab));

            return Task.CompletedTask;
        });

    [Fact]
    public Task be_restored_on_the_memories_when_it_was_minimised()
        => RunAsync((main, window, _) =>
        {
            window.WindowState = WindowState.Minimized;

            main.ShowMemories();

            (window.IsVisible, window.WindowState).ShouldBe((true, WindowState.Normal));

            return Task.CompletedTask;
        });

    [Fact]
    public Task come_forward_once_for_each_request_however_often_it_was_hidden_and_shown()
        => RunAsync((main, window, tray) =>
        {
            for (var round = 0; round < 3; round++)
            {
                window.Close();
                tray.Show();
            }

            Dispatcher.UIThread.RunJobs();
            var activated = 0;
            window.Activated += (_, _) => activated++;

            main.ShowMemories();
            Dispatcher.UIThread.RunJobs();

            activated.ShouldBe(1);

            return Task.CompletedTask;
        });

    [Fact]
    public Task open_at_its_saved_placement_for_the_memories()
        => RunAsync(async (main, window, _) =>
        {
            window.Position = new(120, 90);
            (window.Width, window.Height) = (900, 600);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            window.Close();
            window.Position = new(5, 5);

            main.ShowMemories();

            (window.Position, window.ClientSize).ShouldBe((new PixelPoint(120, 90), new Size(900, 600)));
        });

    private async Task RunAsync(Func<MainWindowViewModel, Window, TrayLifecycle, Task> test)
    {
        _ = await temporary.MigratedAsync();
        var builder = Host.CreateApplicationBuilder();
        _ = builder.Services.AddPhotoManager();
        builder.Services.Replace(ServiceDescriptor.Singleton(temporary.Database));
        using var host = builder.Build();
        await HeadlessUi.Run(async () =>
        {
            var main = host.Services.GetRequiredService<MainWindowViewModel>();
            var window = new MainWindow { DataContext = main };
            using var desktop = new ClassicDesktopStyleApplicationLifetime();
            var tray = App.KeepInTray(window, main, new AvaloniaTrayHost(window, desktop, Path.Combine(folder, "window-placement.json"), NullLogger<AvaloniaTrayHost>.Instance));
            window.Show();

            await test(main, window, tray);

            tray.Quit();
        });
    }
}
