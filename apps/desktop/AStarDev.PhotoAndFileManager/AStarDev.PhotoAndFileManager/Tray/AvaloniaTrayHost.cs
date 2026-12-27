using AStarDev.Desktop.WindowPlacement;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.Tray;

/// <summary>The real main window and desktop lifetime behind <see cref="ITrayHost"/>.</summary>
internal sealed class AvaloniaTrayHost : ITrayHost
{
    private readonly Window window;
    private readonly IClassicDesktopStyleApplicationLifetime desktop;

    /// <summary>Takes the window and lifetime, and has the window open where it last was. Create it on the UI thread, before the window first shows.</summary>
    /// <param name="window">The main window.</param>
    /// <param name="desktop">The desktop lifetime; its shutdown is the app's normal exit path.</param>
    /// <param name="placementPath">The file that keeps the window's placement between runs.</param>
    /// <param name="logger">Where a failed read or save of the placement is logged.</param>
    public AvaloniaTrayHost(Window window, IClassicDesktopStyleApplicationLifetime desktop, string placementPath, ILogger<AvaloniaTrayHost> logger)
    {
        (this.window, this.desktop) = (window, desktop);
        WindowPlacementMemory.Attach(window, placementPath, logger);
    }

    /// <inheritdoc/>
    public void Show()
    {
        window.Show();
        if (window.WindowState == WindowState.Minimized) window.WindowState = WindowState.Normal;
        window.Activate();
    }

    /// <inheritdoc/>
    public void Hide() => window.Hide();

    /// <inheritdoc/>
    public void Exit() => desktop.Shutdown();
}
