using AStarDev.WallhavenScraper.Localisation;
using Avalonia.Controls;
using Avalonia.Platform;

namespace AStarDev.WallhavenScraper.Tray;

/// <summary>Builds the system tray icon, with the app's own icon and the menu Show and Quit, over a <see cref="TrayLifecycle"/>.</summary>
internal static class TrayIconFactory
{
    /// <summary>Creates the icon. Clicking it shows the window, like Show.</summary>
    public static TrayIcon Create(TrayLifecycle lifecycle, LocalisationService localisation)
    {
        var show = new NativeMenuItem(localisation.Get(TrayText.Show));
        show.Click += (_, _) => lifecycle.Show();
        var quit = new NativeMenuItem(localisation.Get(TrayText.Quit));
        quit.Click += (_, _) => lifecycle.Quit();
        using var image = AssetLoader.Open(new Uri("avares://AStarDev.WallhavenScraper/Assets/astar-logo.ico"));
        var icon = new TrayIcon { Icon = new WindowIcon(image), ToolTipText = localisation.Get(SettingsText.WindowTitle), Menu = [show, new NativeMenuItemSeparator(), quit] };
        icon.Clicked += (_, _) => lifecycle.Show();

        return icon;
    }
}
