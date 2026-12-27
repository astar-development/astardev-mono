using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;

namespace AStarDev.PhotoAndFileManager.Tray;

/// <summary>The real main window and desktop lifetime behind <see cref="ITrayHost"/>.</summary>
/// <param name="window">The main window.</param>
/// <param name="desktop">The desktop lifetime; its shutdown is the app's normal exit path.</param>
internal sealed class AvaloniaTrayHost(Window window, IClassicDesktopStyleApplicationLifetime desktop) : ITrayHost
{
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
