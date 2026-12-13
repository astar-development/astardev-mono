using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.Wallpaper;

/// <summary>The desktops whose wallpaper the photo manager can set.</summary>
internal enum WallpaperDesktop
{
    /// <summary>GNOME, and desktops built on it such as Ubuntu's: <c>org.gnome.desktop.background</c>.</summary>
    Gnome,

    /// <summary>Cinnamon, as on Linux Mint: <c>org.cinnamon.desktop.background</c>.</summary>
    Cinnamon,

    /// <summary>KDE Plasma: <c>plasma-apply-wallpaperimage</c>, which sets every screen.</summary>
    Plasma
}

/// <summary>One program run that sets the wallpaper.</summary>
/// <param name="Program">The program.</param>
/// <param name="Arguments">Its arguments.</param>
internal sealed record DesktopCommand(string Program, IReadOnlyList<string> Arguments);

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

    /// <summary>
    /// The commands that set the wallpaper to the picture at <paramref name="path"/>, run in order: GNOME's light and dark pictures, Cinnamon's one picture,
    /// or Plasma's picture on every screen, zoomed to cover it.
    /// </summary>
    /// <param name="desktop">The desktop.</param>
    /// <param name="path">The picture's full path.</param>
    public static IReadOnlyList<DesktopCommand> Commands(WallpaperDesktop desktop, string path)
    {
        var uri = new Uri(path).AbsoluteUri;

        return desktop switch
        {
            WallpaperDesktop.Cinnamon => [Gsettings("org.cinnamon.desktop.background", "picture-uri", uri)],
            WallpaperDesktop.Plasma => [new DesktopCommand("plasma-apply-wallpaperimage", ["--fill-mode", "preserveAspectCrop", path])],
            _ => [Gsettings("org.gnome.desktop.background", "picture-uri", uri), Gsettings("org.gnome.desktop.background", "picture-uri-dark", uri)]
        };
    }

    private static DesktopCommand Gsettings(string schema, string key, string uri) => new("gsettings", ["set", schema, key, uri]);
}
