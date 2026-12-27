using AStarDev.Desktop.WindowPlacement;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.UI.Tray;

/// <summary>The real main window and desktop lifetime behind <see cref="IMainWindowHost"/> and <see cref="IApplicationExit"/>. Does nothing until <see cref="Attach"/> is called.</summary>
/// <param name="placementPath">The file that keeps the window's placement between runs.</param>
/// <param name="logger">Where a failed read or save of the placement is logged.</param>
internal sealed class AvaloniaShell(string placementPath, ILogger<AvaloniaShell> logger) : IMainWindowHost, IApplicationExit
{
    private IClassicDesktopStyleApplicationLifetime? lifetime;

    /// <summary>The main window once attached, for dialogs that need an owner; <see langword="null"/> before.</summary>
    public Window? Window { get; private set; }

    /// <summary>Supplies the window and lifetime, and has the window open where it last was. Call once the desktop lifetime exists, before the window first shows.</summary>
    public void Attach(Window window, IClassicDesktopStyleApplicationLifetime desktop)
    {
        Window = window;
        lifetime = desktop;
        WindowPlacementMemory.Attach(window, placementPath, logger);
    }

    /// <inheritdoc/>
    public void Show()
    {
        Window?.Show();
        Window?.Activate();
    }

    /// <inheritdoc/>
    public void Hide() => Window?.Hide();

    /// <inheritdoc/>
    public void Exit() => lifetime?.Shutdown();
}
