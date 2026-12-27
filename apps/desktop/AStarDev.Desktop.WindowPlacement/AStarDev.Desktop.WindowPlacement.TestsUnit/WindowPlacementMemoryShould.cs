using AStarDev.FunctionalParadigm;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Themes.Fluent;
using Microsoft.Extensions.Logging;

namespace AStarDev.Desktop.WindowPlacement.TestsUnit;

public sealed class WindowPlacementMemoryShould : IDisposable
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(WindowPlacementMemoryShould)));

    private readonly string folder = Directory.CreateTempSubdirectory("placement").FullName;
    private readonly RecordingLogger logger = new();

    private string FilePath => Path.Combine(folder, "window-placement.json");

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<TestApp>().UseHeadless(new AvaloniaHeadlessPlatformOptions());

    public void Dispose() => Directory.Delete(folder, true);

    [Theory]
    [InlineData("/state", "/state/astardev-test/window-placement.json")]
    [InlineData(null, "/home/me/.local/state/astardev-test/window-placement.json")]
    [InlineData(" ", "/home/me/.local/state/astardev-test/window-placement.json")]
    [InlineData("relative", "/home/me/.local/state/astardev-test/window-placement.json")]
    public void keep_the_file_in_the_xdg_state_folder(string? xdgStateHome, string expected)
        => WindowPlacementMemory.DefaultPath("astardev-test", xdgStateHome, "/home/me").ShouldBe(expected);

    [Fact]
    public Task leave_the_window_alone_and_log_nothing_when_nothing_is_saved()
        => RunAsync(async () =>
        {
            var window = Attached();
            window.Show();

            (window.Width, window.Height).ShouldBe((640, 480));
            logger.Events.ShouldBeEmpty();
            window.Close();
            await Task.CompletedTask;
        });

    [Fact]
    public Task open_at_the_default_size_and_log_when_the_file_is_corrupt()
        => RunAsync(async () =>
        {
            await File.WriteAllTextAsync(FilePath, "{ not json", TestContext.Current.CancellationToken);
            var window = Attached();
            window.Show();

            (window.Width, window.Height).ShouldBe((640, 480));
            logger.Events.ShouldBe([12000]);
            window.Close();
        });

    [Fact]
    public Task place_the_window_as_it_first_shows()
        => RunAsync(async () =>
        {
            Save(new(null, 100, 60, 800, 500, false));
            var window = Attached();
            window.Show();

            (window.Position, window.ClientSize, window.WindowState).ShouldBe((new PixelPoint(100, 60), new Size(800, 500), WindowState.Normal));
            window.Close();
            await Task.CompletedTask;
        });

    [Fact]
    public Task save_the_settled_placement_when_the_window_hides()
        => RunAsync(async () =>
        {
            var window = Attached();
            window.Show();
            window.Position = new(120, 90);
            window.Width = 900;
            await SettleAsync();
            window.Hide();

            Saved().ShouldBe(new(null, 120, 90, 900, 480, false));
            window.Close();
        });

    [Fact]
    public Task save_when_the_window_closes()
        => RunAsync(async () =>
        {
            var window = Attached();
            window.Show();
            window.Position = new(120, 90);
            await SettleAsync();
            window.Close();

            Saved().ShouldBe(new(null, 120, 90, 640, 480, false));
        });

    [Fact]
    public Task put_the_window_back_when_it_shows_again()
        => RunAsync(async () =>
        {
            var window = Attached();
            window.Show();
            window.Position = new(120, 90);
            await SettleAsync();
            window.Hide();
            window.Position = new(0, 0);
            window.Show();

            window.Position.ShouldBe(new PixelPoint(120, 90));
            window.Close();
        });

    [Fact]
    public Task keep_the_normal_bounds_of_a_maximised_window()
        => RunAsync(async () =>
        {
            Save(new(null, 100, 60, 800, 500, false));
            var window = Attached();
            window.Show();
            await SettleAsync();
            window.WindowState = WindowState.Maximized;
            window.Position = new(0, 0);
            await SettleAsync();
            window.Hide();

            Saved().ShouldBe(new(null, 100, 60, 800, 500, true));
            window.Close();
        });

    [Fact]
    public Task reopen_a_window_minimised_from_maximised_as_maximised()
        => RunAsync(async () =>
        {
            Save(new(null, 100, 60, 800, 500, true));
            var window = Attached();
            window.Show();
            window.WindowState.ShouldBe(WindowState.Maximized);
            await SettleAsync();
            window.WindowState = WindowState.Minimized;
            await SettleAsync();
            window.Hide();

            Saved().ShouldBe(new(null, 100, 60, 800, 500, true));
            window.Show();
            window.WindowState.ShouldBe(WindowState.Maximized);
            window.Close();
        });

    [Fact]
    public Task log_a_failed_save_and_carry_on()
        => RunAsync(async () =>
        {
            _ = Directory.CreateDirectory(FilePath + ".tmp");
            var window = Attached();
            window.Show();
            window.Position = new(120, 90);
            await SettleAsync();
            window.Hide();

            logger.Events.ShouldBe([12001]);
            window.Close();
        });

    private Window Attached()
    {
        var window = new Window { Width = 640, Height = 480 };
        WindowPlacementMemory.Attach(window, FilePath, logger);

        return window;
    }

    private void Save(SavedPlacement saved) => PlacementFile.Write(FilePath, saved).ShouldBeOfType<Success<Unit>>();

    private SavedPlacement Saved() => PlacementFile.Read(FilePath).ShouldBeOfType<Success<Option<SavedPlacement>>>().Value.ShouldBeOfType<Option<SavedPlacement>.Some>().Value;

    private static Task SettleAsync() => Task.Delay(WindowPlacementMemory.SettleTime * 3, TestContext.Current.CancellationToken);

    private static Task RunAsync(Func<Task> test) => Session.Value.Dispatch(async () => { await test(); return true; }, TestContext.Current.CancellationToken);

    private sealed class TestApp : Avalonia.Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());
    }

    private sealed class RecordingLogger : ILogger
    {
        public List<int> Events { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => Events.Add(eventId.Id);
    }
}
