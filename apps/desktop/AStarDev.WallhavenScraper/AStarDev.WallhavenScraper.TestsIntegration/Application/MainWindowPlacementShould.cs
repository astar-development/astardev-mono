using AStarDev.WallhavenScraper.Application;
using AStarDev.WallhavenScraper.Localisation;
using Avalonia;
using Avalonia.Headless;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.WallhavenScraper.TestsIntegration.Application;

/// <summary>Kept out of the unit tests: the headless app becomes <c>Application.Current</c> for the whole process.</summary>
public sealed class MainWindowPlacementShould : IDisposable
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(MainWindowPlacementShould)));

    private readonly string folder = Directory.CreateTempSubdirectory("wallhaven-placement-").FullName;

    /// <summary>Builds the headless app; <see cref="HeadlessUnitTestSession"/> finds this by name.</summary>
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    public void Dispose() => Directory.Delete(folder, true);

    [Fact]
    public Task OpenAtTheDefaultSizeThenWhereItWasWhenItLastHid()
        => Session.Value.Dispatch(async () =>
        {
            using var host = App.CreateHost(Path.Combine(folder, "scraper.db"));
            LocalisationHost.Service = host.Services.GetRequiredService<LocalisationService>();
            var placementPath = Path.Combine(folder, "window-placement.json");

            var first = App.CreateWindow(host.Services, placementPath);
            first.Show();
            first.ClientSize.ShouldBe(new Size(1000, 760));
            first.Position = new(120, 90);
            (first.Width, first.Height) = (900, 600);
            await Task.Delay(TimeSpan.FromSeconds(1), TestContext.Current.CancellationToken);
            first.Hide();

            var second = App.CreateWindow(host.Services, placementPath);
            second.Show();

            (second.Position, second.ClientSize).ShouldBe((new PixelPoint(120, 90), new Size(900, 600)));
            first.Close();
            second.Close();

            return true;
        }, TestContext.Current.CancellationToken);
}
