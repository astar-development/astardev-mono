using Avalonia;

namespace AStarDev.WallhavenScraper.Application;

/// <summary>Starts the Avalonia desktop app.</summary>
internal static class Program
{
    [STAThread]
    public static void Main(string[] args) => BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);

    /// <summary>The Avalonia configuration; also used by the visual designer.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().WithInterFont().LogToTrace();
}
