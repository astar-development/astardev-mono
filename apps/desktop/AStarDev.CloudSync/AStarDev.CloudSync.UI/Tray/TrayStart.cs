namespace AStarDev.CloudSync.UI.Tray;

/// <summary>Whether the client starts with its window hidden in the tray, as the start at login autostart entry asks.</summary>
internal static class TrayStart
{
    /// <summary>The command-line option that starts the client in the tray.</summary>
    public const string Option = "--tray";

    /// <summary>Whether <paramref name="args"/> ask for the window to stay hidden.</summary>
    /// <param name="args">The command-line arguments.</param>
    public static bool Hidden(IReadOnlyList<string> args) => args.Contains(Option);
}
