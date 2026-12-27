using AStarDev.PhotoAndFileManager.Localisation;
using Avalonia.Controls;
using Avalonia.Platform;

namespace AStarDev.PhotoAndFileManager.Tray;

/// <summary>Builds the system tray icon and its menu over a <see cref="TrayLifecycle"/>.</summary>
internal static class TrayIconFactory
{
    /// <summary>Creates the icon, with the app's own icon and the menu Show and Quit. Clicking the icon shows the window.</summary>
    /// <param name="lifecycle">Where the tray commands go.</param>
    /// <param name="localisation">The menu texts.</param>
    public static TrayIcon Create(TrayLifecycle lifecycle, LocalisationService localisation)
    {
        var menu = new NativeMenu();
        menu.Items.Add(Item(localisation.Get(PhotoManagerText.TrayShow), lifecycle.Show));
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(Item(localisation.Get(PhotoManagerText.TrayQuit), lifecycle.Quit));
        var icon = new TrayIcon
        {
            Icon = new WindowIcon(AssetLoader.Open(new Uri("avares://AStarDev.PhotoAndFileManager/Assets/astar-logo.ico"))),
            ToolTipText = localisation.Get(PhotoManagerText.WindowTitle),
            Menu = menu,
        };
        icon.Clicked += (_, _) => lifecycle.Show();

        return icon;
    }

    private static NativeMenuItem Item(string header, Action onClick)
    {
        var item = new NativeMenuItem(header);
        item.Click += (_, _) => onClick();

        return item;
    }
}
