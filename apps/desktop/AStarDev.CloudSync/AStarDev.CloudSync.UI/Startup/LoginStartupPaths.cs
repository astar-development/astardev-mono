namespace AStarDev.CloudSync.UI.Startup;

/// <summary>Where starting CloudSync at login keeps its files.</summary>
/// <param name="UnitFile">The daemon's systemd user unit.</param>
/// <param name="AutostartEntry">The XDG autostart entry that starts the desktop client in the tray.</param>
/// <param name="DaemonFolder">The folder the daemon is published to.</param>
internal sealed record LoginStartupPaths(string UnitFile, string AutostartEntry, string DaemonFolder)
{
    /// <summary>The daemon's assembly, which the unit runs.</summary>
    public string Daemon => Path.Combine(DaemonFolder, "AStarDev.CloudSync.Daemon.dll");

    /// <summary>
    /// The unit in <c>$XDG_CONFIG_HOME/systemd/user</c>, the entry in <c>$XDG_CONFIG_HOME/autostart</c> and the daemon in <c>$XDG_DATA_HOME/astardev-cloudsync</c>;
    /// <c>~/.config</c> and <c>~/.local/share</c> stand in for a folder that is unset or not absolute, as the XDG base directory specification asks.
    /// </summary>
    /// <param name="xdgConfigHome">The <c>XDG_CONFIG_HOME</c> value.</param>
    /// <param name="xdgDataHome">The <c>XDG_DATA_HOME</c> value.</param>
    /// <param name="homeDirectory">The user's home folder.</param>
    public static LoginStartupPaths For(string? xdgConfigHome, string? xdgDataHome, string homeDirectory)
    {
        var config = Absolute(xdgConfigHome) ?? Path.Combine(homeDirectory, ".config");
        var data = Absolute(xdgDataHome) ?? Path.Combine(homeDirectory, ".local", "share");

        return new(
            Path.Combine(config, "systemd", "user", LoginStartupFiles.UnitName),
            Path.Combine(config, "autostart", LoginStartupFiles.EntryName),
            Path.Combine(data, "astardev-cloudsync"));
    }

    private static string? Absolute(string? folder) => !string.IsNullOrWhiteSpace(folder) && Path.IsPathRooted(folder) ? folder : null;
}
