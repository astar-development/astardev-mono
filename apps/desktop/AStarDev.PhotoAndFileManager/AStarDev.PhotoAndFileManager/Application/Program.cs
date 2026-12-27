using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.Schedule;
using Avalonia;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>Starts the Avalonia desktop app, or runs a headless verb such as <c>wallpaper next</c> for a systemd timer and exits.</summary>
internal static class Program
{
    /// <summary>Runs <c>wallpaper next</c> or <c>memories notify</c> without a window, else opens the app.</summary>
    /// <param name="args">The command-line arguments.</param>
    /// <returns>The exit code: see <see cref="ScheduledRun"/> for the verbs.</returns>
    public static async Task<int> Main(string[] args)
    {
        // Nothing is awaited before the app starts, so Avalonia still runs on the main thread.
        if (ScheduledRun.Parse(args) is not Option<ScheduledJob>.Some { Value: var job }) return BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

        using var host = App.CreateHost();

        return await ScheduledRun.RunAsync(job, Environment.GetEnvironmentVariable, host.Services, CancellationToken.None);
    }

    /// <summary>The Avalonia configuration; also used by the visual designer.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
