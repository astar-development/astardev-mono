using AStarDev.FunctionalParadigm;

namespace AStarDev.PhotoManager.Wallpaper;

/// <summary>The desktops whose wallpaper the photo manager can set.</summary>
internal enum WallpaperDesktop
{
    /// <summary>GNOME, and desktops built on it such as Ubuntu's: <c>org.gnome.desktop.background</c>.</summary>
    Gnome,

    /// <summary>Cinnamon, as on Linux Mint: <c>org.cinnamon.desktop.background</c>.</summary>
    Cinnamon
}

/// <summary>Finds the desktop from <c>XDG_CURRENT_DESKTOP</c> and builds the <c>gsettings</c> calls that set its wallpaper.</summary>
internal static class DesktopBackground
{
    /// <summary>The program that sets the wallpaper.</summary>
    public const string Program = "gsettings";

    /// <summary>The desktop named in <paramref name="currentDesktop"/>, a colon-separated list such as <c>ubuntu:GNOME</c> or <c>X-Cinnamon</c>; case is ignored.</summary>
    /// <param name="currentDesktop">The <c>XDG_CURRENT_DESKTOP</c> value.</param>
    /// <returns>The desktop; none when it is unset or neither GNOME nor Cinnamon.</returns>
    public static Option<WallpaperDesktop> Detect(string? currentDesktop)
    {
        var names = (currentDesktop ?? string.Empty).Split(':', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
        bool Named(string name) => names.Contains(name, StringComparer.OrdinalIgnoreCase);

        return Named("X-Cinnamon") || Named("Cinnamon") ? Option.Some(WallpaperDesktop.Cinnamon)
            : Named("GNOME") ? Option.Some(WallpaperDesktop.Gnome)
            : Option.None<WallpaperDesktop>();
    }

    /// <summary>The <see cref="Program"/> argument lists that set the wallpaper to <paramref name="uri"/>, run in order: GNOME's light and dark pictures, or Cinnamon's one picture.</summary>
    /// <param name="desktop">The desktop.</param>
    /// <param name="uri">The picture's <c>file://</c> URI.</param>
    public static IReadOnlyList<IReadOnlyList<string>> GsettingsArguments(WallpaperDesktop desktop, string uri)
        => desktop == WallpaperDesktop.Cinnamon
            ? [["set", "org.cinnamon.desktop.background", "picture-uri", uri]]
            : [["set", "org.gnome.desktop.background", "picture-uri", uri], ["set", "org.gnome.desktop.background", "picture-uri-dark", uri]];
}
