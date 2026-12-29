using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>The photo and file manager's only window.</summary>
public partial class MainWindow : Window
{
    /// <summary>Loads the window declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow() => InitializeComponent();

    /// <summary>Remembers the largest screen as the size wallpaper photos must be at least, for the timer and headless runs alike.</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (DataContext is not MainWindowViewModel main) return;

        if (Screens is { } screens) _ = main.Wallpaper.RememberScreenAsync([.. screens.All.Select(screen => screen.Bounds.Size)], CancellationToken.None);
    }
}
