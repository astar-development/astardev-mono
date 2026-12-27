using Avalonia.Controls;

namespace AStarDev.PhotoAndFileManager.Application;

/// <summary>The photo and file manager's only window.</summary>
public partial class MainWindow : Window
{
    /// <summary>Loads the window declared in <c>MainWindow.axaml</c>.</summary>
    public MainWindow() => InitializeComponent();

    /// <summary>Remembers the largest screen as the size wallpaper photos must be at least, for the timer and headless runs alike, and comes to the front when the memories are asked for.</summary>
    protected override void OnOpened(EventArgs e)
    {
        base.OnOpened(e);
        if (DataContext is not MainWindowViewModel main) return;

        if (Screens is { } screens) _ = main.Wallpaper.RememberScreenAsync([.. screens.All.Select(screen => screen.Bounds.Size)], CancellationToken.None);
        main.ShowRequested += (_, _) => ComeForward();
    }

    private void ComeForward()
    {
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
    }
}
