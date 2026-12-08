using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.UI.Search;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Themes.Fluent;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.UI.Layout.TestsUnit;

/// <summary>Runs view tests on one shared headless Avalonia UI thread that measures text with Skia and the Inter font, as the app does.</summary>
internal static class HeadlessUi
{
    private static readonly Lazy<HeadlessUnitTestSession> Session = new(() => HeadlessUnitTestSession.StartNew(typeof(HeadlessUi)));

    /// <summary>Runs <paramref name="action"/> on the headless UI thread.</summary>
    public static Task Run(Func<Task> action) => Session.Value.Dispatch(async () => { await action(); return true; }, TestContext.Current.CancellationToken);

    /// <summary>Builds the headless app; <see cref="HeadlessUnitTestSession"/> finds this by name.</summary>
    public static AppBuilder BuildAvaloniaApp()
        => AppBuilder.Configure<TestApp>().UseSkia().WithInterFont().UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });

    /// <summary>Shows <paramref name="view"/> in a window <paramref name="width"/> wide and lays it out before any data arrives.</summary>
    public static Window Show(Control view, double width)
    {
        var window = new Window { Width = width, Height = 900, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        return window;
    }

    /// <summary>Lets pending bindings and layout run, then finds the text block showing <paramref name="text"/>.</summary>
    public static TextBlock Settled(Window window, string text)
    {
        Dispatcher.UIThread.RunJobs();
        window.UpdateLayout();

        return window.GetVisualDescendants().OfType<TextBlock>().Single(block => block.Text == text);
    }

    /// <summary>The thumbnail tiles shown, in order: the borders named <c>Tile</c>.</summary>
    public static IReadOnlyList<Border> Tiles(Window window) => [.. window.GetVisualDescendants().OfType<Border>().Where(border => border.Name == "Tile")];

    /// <summary>Resolves the registered screen of type <typeparamref name="T"/>.</summary>
    public static T Screen<T>(this IServiceProvider services) => services.GetServices<IScreen>().OfType<T>().Single();

    /// <summary>A thumbnail loader that never finds a thumbnail.</summary>
    public sealed class NoThumbnails : IThumbnailLoader
    {
        /// <inheritdoc/>
        public Task<IImage?> LoadAsync(string path, CancellationToken cancellationToken) => Task.FromResult<IImage?>(null);
    }

    private sealed class TestApp : Avalonia.Application
    {
        public override void Initialize() => Styles.Add(new FluentTheme());
    }
}
