using System.Runtime.InteropServices;
using AStarDev.CloudSync.Presentation.Localisation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace AStarDev.CloudSync.UI.Tray;

/// <summary>Builds the system tray icon and its menu over a <see cref="TrayLifecycle"/>.</summary>
internal static class TrayIconFactory
{
    /// <summary>
    /// Creates the icon with the menu Open dashboard, Conflicts (with the count), Pause sync, Resume sync, Settings, Exit CloudSync. Clicking the icon opens the Dashboard.
    /// The icon shape and tooltip follow <see cref="TrayLifecycle.IconState"/>, and a badge, the tooltip and the Conflicts item follow <see cref="TrayLifecycle.ConflictCount"/>; all redraw whenever either changes. Pause sync and Resume sync are enabled as <see cref="TrayLifecycle.CanPauseSync"/>
    /// and <see cref="TrayLifecycle.CanResumeSync"/> say, and the tooltip says when syncing is paused.
    /// Every text is read again when the language changes.
    /// </summary>
    public static TrayIcon Create(TrayLifecycle lifecycle, ILocalisationService localisation)
    {
        var conflicts = Item(lifecycle.OpenConflicts);
        (NativeMenuItem Item, LocalisationKey Key)[] labelled = [
            (Item(lifecycle.OpenDashboard), TrayText.OpenDashboard),
            (Item(lifecycle.PauseSync), TrayText.PauseSync),
            (Item(lifecycle.ResumeSync), TrayText.ResumeSync),
            (Item(lifecycle.OpenSettings), TrayText.Settings),
            (Item(lifecycle.Exit), TrayText.Exit)];
        var menu = new NativeMenu();
        menu.Items.Add(labelled[0].Item);
        menu.Items.Add(conflicts);
        menu.Items.Add(labelled[1].Item);
        menu.Items.Add(labelled[2].Item);
        menu.Items.Add(labelled[3].Item);
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(labelled[4].Item);
        Label(labelled, localisation);
        var icon = new TrayIcon { Menu = menu };
        Apply(icon, conflicts, lifecycle, localisation);
        ApplyPause(labelled[1].Item, labelled[2].Item, lifecycle);
        lifecycle.IconStateChanged += (_, _) => ApplyPause(labelled[1].Item, labelled[2].Item, lifecycle);
        WatchForUpdates(icon, conflicts, labelled, lifecycle, localisation);

        return icon;
    }

    private static void WatchForUpdates(TrayIcon icon, NativeMenuItem conflicts, (NativeMenuItem Item, LocalisationKey Key)[] labelled, TrayLifecycle lifecycle, ILocalisationService localisation)
    {
        icon.Clicked += (_, _) => lifecycle.OpenDashboard();
        lifecycle.IconStateChanged += (_, _) => Apply(icon, conflicts, lifecycle, localisation);
        localisation.PropertyChanged += (_, _) =>
        {
            Label(labelled, localisation);
            Apply(icon, conflicts, lifecycle, localisation);
        };
    }

    private static void Apply(TrayIcon icon, NativeMenuItem conflicts, TrayLifecycle lifecycle, ILocalisationService localisation)
    {
        var level = lifecycle.IconState;
        var count = lifecycle.ConflictCount;
        var bitmap = new WriteableBitmap(new PixelSize(TrayIconPixels.Size, TrayIconPixels.Size), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Premul);
        using (var buffer = bitmap.Lock()) Marshal.Copy(TrayIconPixels.Render(level, count > 0), 0, buffer.Address, TrayIconPixels.Size * TrayIconPixels.Size * 4);
        icon.Icon = new WindowIcon(bitmap);
        icon.ToolTipText = TrayState.ToolTipFor(level, count, localisation, lifecycle.CanResumeSync);
        conflicts.Header = count > 0 ? localisation.Format(TrayText.Conflicts_Count, ("count", count)) : localisation.Get(TrayText.Conflicts);
    }

    private static void ApplyPause(NativeMenuItem pause, NativeMenuItem resume, TrayLifecycle lifecycle)
    {
        pause.IsEnabled = lifecycle.CanPauseSync;
        resume.IsEnabled = lifecycle.CanResumeSync;
    }

    private static void Label((NativeMenuItem Item, LocalisationKey Key)[] labelled, ILocalisationService localisation)
    {
        foreach (var (item, key) in labelled)
            item.Header = localisation.Get(key);
    }

    private static NativeMenuItem Item(Action onClick)
    {
        var item = new NativeMenuItem();
        item.Click += (_, _) => onClick();

        return item;
    }
}
