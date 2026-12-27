using Avalonia;

namespace AStarDev.Desktop.WindowPlacement;

/// <summary>A connected monitor. Bounds are in physical pixels. The working area is left out on purpose: KWin gives XWayland one unscaled area for all monitors, which is wrong on a scaled or second monitor.</summary>
internal sealed record Monitor(string? Name, PixelRect Bounds, double Scaling, bool IsPrimary);

/// <summary>Where to open a window: its frame's top left corner in physical pixels and its content size in logical pixels.</summary>
internal sealed record FittedPlacement(PixelPoint Position, Size Size);

/// <summary>Turns a saved placement into one the user can reach on the monitors connected now.</summary>
internal static class PlacementFitter
{
    private const int GrabWidth = 100;

    // shortcut: fixed sizes, as the real frame and panels are unknown before the window shows; raise them if a taller title bar or panel covers part of a shrunk window.
    private const int TitleBarHeight = 32;
    private const int PanelMargin = 56;

    /// <summary>
    /// Keeps the saved size and position relative to the saved monitor while the title bar can still be reached there or on a neighbour.
    /// Otherwise centres the window, shrunk to fit, on the primary monitor, or on its own monitor when it is maximised there.
    /// </summary>
    /// <param name="saved">The saved placement.</param>
    /// <param name="monitors">The monitors connected now.</param>
    /// <returns>The placement to use in the normal state; or <see langword="null"/> when there is no monitor.</returns>
    public static FittedPlacement? Fit(SavedPlacement saved, IReadOnlyList<Monitor> monitors)
    {
        var size = new Size(saved.Width, saved.Height);
        var own = monitors.FirstOrDefault(monitor => monitor.Name == saved.Monitor);
        if (own is not null)
        {
            var position = own.Bounds.Position + new PixelPoint(saved.X, saved.Y);
            if (monitors.Any(monitor => CanGrab(position, size, own.Scaling, monitor.Bounds))) return new(position, size);
        }

        var target = (saved.IsMaximised ? own : null) ?? monitors.FirstOrDefault(monitor => monitor.IsPrimary) ?? monitors.FirstOrDefault();

        return target is null ? null : Centre(size, target);
    }

    private static bool CanGrab(PixelPoint position, Size size, double scaling, PixelRect area)
    {
        var titleBar = new PixelRect(position, PixelSize.FromSize(new(size.Width, TitleBarHeight), scaling));
        var visible = titleBar.Intersect(area);

        return visible.Height == titleBar.Height && visible.Width >= Math.Min(titleBar.Width, GrabWidth * scaling);
    }

    private static FittedPlacement Centre(Size wanted, Monitor monitor)
    {
        var available = monitor.Bounds.Size.ToSize(monitor.Scaling);
        var size = new Size(Math.Min(wanted.Width, available.Width - (2 * PanelMargin)), Math.Min(wanted.Height, available.Height - (2 * PanelMargin) - TitleBarHeight));
        var frame = PixelSize.FromSize(new(size.Width, size.Height + TitleBarHeight), monitor.Scaling);

        return new(new(monitor.Bounds.X + ((monitor.Bounds.Width - frame.Width) / 2), monitor.Bounds.Y + ((monitor.Bounds.Height - frame.Height) / 2)), size);
    }
}
