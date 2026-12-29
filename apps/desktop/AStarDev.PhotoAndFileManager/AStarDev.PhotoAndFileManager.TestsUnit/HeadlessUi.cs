using AStarDev.PhotoAndFileManager.Application;
using Avalonia;
using Avalonia.Headless;

namespace AStarDev.PhotoAndFileManager.TestsUnit;

/// <summary>Runs window tests on one shared headless Avalonia UI thread, with the app's own styles.</summary>
internal static class HeadlessUi
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessUi)));

    /// <summary>Runs <paramref name="action"/> on the headless UI thread.</summary>
    public static Task Run(Func<Task> action) => Session.Value.Dispatch(async () => { await action(); return true; }, TestContext.Current.CancellationToken);

    /// <summary>Builds the headless app; <see cref="HeadlessUnitTestSession"/> finds this by name.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());
}
