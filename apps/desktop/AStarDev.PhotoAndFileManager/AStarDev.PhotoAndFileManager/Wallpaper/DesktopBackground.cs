using System.Text.Json;
using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoAndFileManager.Wallpaper;

/// <summary>The desktops whose wallpaper the photo and file manager can set.</summary>
internal enum WallpaperDesktop
{
    /// <summary>GNOME, and desktops built on it such as Ubuntu's: <c>org.gnome.desktop.background</c>.</summary>
    Gnome,

    /// <summary>Cinnamon, as on Linux Mint: <c>org.cinnamon.desktop.background</c>.</summary>
    Cinnamon,

    /// <summary>KDE Plasma: a Plasma script over D-Bus, which sets a different picture on each screen.</summary>
    Plasma
}

/// <summary>One program run that sets the wallpaper.</summary>
/// <param name="Program">The program.</param>
/// <param name="Arguments">Its arguments.</param>
internal sealed record DesktopCommand(string Program, IReadOnlyList<string> Arguments);

/// <summary>One screen to set a wallpaper on.</summary>
/// <param name="Screen">Plasma's screen number; 0 on desktops with one wallpaper for every screen.</param>
/// <param name="Width">The width in pixels.</param>
/// <param name="Height">The height in pixels.</param>
internal sealed record WallpaperScreen(int Screen, int Width, int Height);

/// <summary>A wallpaper copy for one screen.</summary>
/// <param name="Screen">The screen's number.</param>
/// <param name="Path">The copy's full path.</param>
internal sealed record ScreenWallpaper(int Screen, string Path);

/// <summary>Finds the desktop from <c>XDG_CURRENT_DESKTOP</c> and builds the commands that set its wallpaper.</summary>
internal static class DesktopBackground
{
    /// <summary>The desktop named in <paramref name="currentDesktop"/>, a colon-separated list such as <c>ubuntu:GNOME</c>, <c>X-Cinnamon</c> or <c>KDE</c>; case is ignored.</summary>
    /// <param name="currentDesktop">The <c>XDG_CURRENT_DESKTOP</c> value.</param>
    /// <returns>The desktop; none when it is unset or not GNOME, Cinnamon or KDE.</returns>
    public static Option<WallpaperDesktop> Detect(string? currentDesktop)
    {
        var names = (currentDesktop ?? string.Empty).Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool Named(string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);

        return Named("X-Cinnamon") || Named("Cinnamon") ? Option.Some(WallpaperDesktop.Cinnamon)
            : Named("GNOME") ? Option.Some(WallpaperDesktop.Gnome)
            : Named("KDE") ? Option.Some(WallpaperDesktop.Plasma)
            : Option.None<WallpaperDesktop>();
    }

    /// <summary>The command that prints Plasma's screens as a JSON array of <c>[screen, width, height]</c>, one per desktop on a screen, for <see cref="ParseScreens"/>.</summary>
    public static DesktopCommand PlasmaScreens { get; } = PlasmaScript(
        "print(JSON.stringify(desktops().filter(function (d) { return d.screen >= 0; }).map(function (d) { var g = screenGeometry(d.screen); return [d.screen, g.width, g.height]; })))");

    /// <summary>The screens in <see cref="PlasmaScreens"/>' output, each once, in screen order.</summary>
    /// <param name="output">What the script printed.</param>
    /// <returns>The screens; or why the output could not be read.</returns>
    public static Result<IReadOnlyList<WallpaperScreen>, string> ParseScreens(string output)
        => Try.Run(() => (IReadOnlyList<WallpaperScreen>)[.. (JsonSerializer.Deserialize<int[][]>(output.Trim()) ?? [])
                .Select(screen => new WallpaperScreen(screen[0], screen[1], screen[2])).DistinctBy(screen => screen.Screen).OrderBy(screen => screen.Screen)])
            .ToResult(exception => $"Plasma's screens could not be read: {exception.Message}");

    /// <summary>
    /// The commands that set the wallpapers, run in order: GNOME's light and dark pictures or Cinnamon's one picture, both the first copy on every screen;
    /// or on Plasma each copy on its own screen, in every activity, zoomed to cover it. A Plasma screen with no copy keeps its wallpaper.
    /// </summary>
    /// <param name="desktop">The desktop.</param>
    /// <param name="copies">The copies, at least one.</param>
    public static IReadOnlyList<DesktopCommand> Commands(WallpaperDesktop desktop, IReadOnlyList<ScreenWallpaper> copies)
    {
        var uri = new Uri(copies[0].Path).AbsoluteUri;

        return desktop switch
        {
            WallpaperDesktop.Cinnamon => [Gsettings("org.cinnamon.desktop.background", "picture-uri", uri)],
            WallpaperDesktop.Plasma => [PlasmaScript(PlasmaWallpapers(copies))],
            _ => [Gsettings("org.gnome.desktop.background", "picture-uri", uri), Gsettings("org.gnome.desktop.background", "picture-uri-dark", uri)]
        };
    }

    // FillMode 2 is Image.PreserveAspectCrop. The file URIs go in as JSON, so no path can break out of the string.
    private static string PlasmaWallpapers(IReadOnlyList<ScreenWallpaper> copies)
        => $"var files = {JsonSerializer.Serialize(copies.ToDictionary(copy => copy.Screen.ToString(System.Globalization.CultureInfo.InvariantCulture), copy => new Uri(copy.Path).AbsoluteUri))}; "
           + "desktops().forEach(function (d) { var file = files[d.screen]; if (!file) return; d.wallpaperPlugin = \"org.kde.image\"; "
           + "d.currentConfigGroup = [\"Wallpaper\", \"org.kde.image\", \"General\"]; d.writeConfig(\"Image\", file); d.writeConfig(\"FillMode\", 2); });";

    private static DesktopCommand PlasmaScript(string script) => new("qdbus-qt6", ["org.kde.plasmashell", "/PlasmaShell", "org.kde.PlasmaShell.evaluateScript", script]);

    private static DesktopCommand Gsettings(string schema, string key, string uri) => new("gsettings", ["set", schema, key, uri]);
}
