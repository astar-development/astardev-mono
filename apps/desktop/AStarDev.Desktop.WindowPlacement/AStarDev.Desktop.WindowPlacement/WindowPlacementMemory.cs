using AStarDev.FunctionalParadigm;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Microsoft.Extensions.Logging;

namespace AStarDev.Desktop.WindowPlacement;

/// <summary>Remembers a window's monitor, position, size and maximised state in a JSON file, and puts the window back there whenever it shows.</summary>
public sealed class WindowPlacementMemory
{
    /// <summary>How long the bounds must rest before they count. X11 reports a move, a resize and a maximise as separate events, so a reading taken between them mixes two placements.</summary>
    internal static readonly TimeSpan SettleTime = TimeSpan.FromMilliseconds(200);

    private readonly Window window;
    private readonly string path;
    private readonly ILogger logger;
    private readonly DispatcherTimer settle;
    private SavedPlacement? current;

    private WindowPlacementMemory(Window window, string path, ILogger logger)
    {
        (this.window, this.path, this.logger) = (window, path, logger);
        current = Read();
        settle = new(SettleTime, DispatcherPriority.Normal, (_, _) => Record());
        settle.Stop();
        window.PositionChanged += (_, _) => Restart();
        window.Resized += (_, _) => Restart();
        window.PropertyChanged += OnPropertyChanged;
    }

    /// <summary>The usual file for an app: <c>&lt;state folder&gt;/&lt;appFolder&gt;/window-placement.json</c>.</summary>
    /// <param name="appFolder">The app's own folder name, such as <c>astardev-cloudsync</c>.</param>
    /// <param name="xdgStateHome">The <c>XDG_STATE_HOME</c> value; <c>~/.local/state</c> stands in when it is unset or not absolute.</param>
    /// <param name="homeDirectory">The user's home folder.</param>
    /// <returns>The file path.</returns>
    public static string DefaultPath(string appFolder, string? xdgStateHome, string homeDirectory)
        => Path.Combine(
            !string.IsNullOrWhiteSpace(xdgStateHome) && Path.IsPathRooted(xdgStateHome) ? xdgStateHome : Path.Combine(homeDirectory, ".local", "state"),
            appFolder,
            "window-placement.json");

    /// <summary>
    /// Reads the saved placement now, applies it each time the window is about to show, and saves it each time the window hides or closes.
    /// Call once, on the UI thread, before the window first shows. With nothing saved the window opens as it would have; a failed read or write is only logged.
    /// </summary>
    /// <param name="window">The window.</param>
    /// <param name="path">The file to keep the placement in, one per app; see <see cref="DefaultPath"/>.</param>
    /// <param name="logger">Where failures are logged.</param>
    public static void Attach(Window window, string path, ILogger logger) => _ = new WindowPlacementMemory(window, path, logger);

    private void OnPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs args)
    {
        if (args.Property == Window.WindowStateProperty)
        {
            Restart();
        }
        else if (args.Property == Visual.IsVisibleProperty && window.IsVisible)
        {
            // Raised before the platform window is mapped, so the window never shows in the wrong place.
            Place();
            Restart();
        }
        else if (args.Property == Visual.IsVisibleProperty)
        {
            settle.Stop();
            Write();
        }
    }

    private void Restart()
    {
        settle.Stop();
        settle.Start();
    }

    private void Record()
    {
        settle.Stop();
        if (!window.IsVisible || window.WindowState is not (WindowState.Normal or WindowState.Maximized) || window.Screens.ScreenFromWindow(window) is not { } screen) return;

        if (window.WindowState == WindowState.Normal)
        {
            var offset = window.Position - screen.Bounds.Position;
            current = new(screen.DisplayName, offset.X, offset.Y, window.ClientSize.Width, window.ClientSize.Height, false);
        }
        else if (current is not null)
        {
            current = current with { Monitor = screen.DisplayName, IsMaximised = true };
        }
    }

    private void Place()
    {
        if (current is null) return;

        var monitors = window.Screens.All.Select(screen => new Monitor(screen.DisplayName, screen.Bounds, screen.Scaling, screen.IsPrimary)).ToList();
        if (PlacementFitter.Fit(current, monitors) is not { } fitted) return;

        window.Position = fitted.Position;
        (window.Width, window.Height) = (fitted.Size.Width, fitted.Size.Height);
        window.WindowState = current.IsMaximised ? WindowState.Maximized : WindowState.Normal;
    }

    private SavedPlacement? Read()
        => PlacementFile.Read(path).Match(
            saved => saved.Match<SavedPlacement?>(placement => placement, () => null),
            exception =>
            {
                WindowPlacementLog.ReadFailed(logger, path, exception);

                return null;
            });

    private void Write()
    {
        if (current is not null && PlacementFile.Write(path, current) is Failure<Unit> failure) WindowPlacementLog.WriteFailed(logger, path, failure.Exception);
    }
}
