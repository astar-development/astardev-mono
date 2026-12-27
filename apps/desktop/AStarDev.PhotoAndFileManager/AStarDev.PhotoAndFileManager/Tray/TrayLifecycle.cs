namespace AStarDev.PhotoAndFileManager.Tray;

/// <summary>The rules of the tray: closing the window hides it, and only <see cref="Quit"/> ends the app.</summary>
/// <param name="host">The window and the desktop lifetime.</param>
internal sealed class TrayLifecycle(ITrayHost host)
{
    private bool quitting;

    /// <summary>Call when the main window is closing.</summary>
    /// <returns><see langword="true"/> when the close must be cancelled because the window was hidden to the tray instead; <see langword="false"/> once <see cref="Quit"/> was called, so the close goes ahead.</returns>
    public bool HandleWindowClosing()
    {
        if (quitting) return false;

        host.Hide();

        return true;
    }

    /// <summary>Tray menu: Show, and a click on the tray icon. Shows and activates the window.</summary>
    public void Show() => host.Show();

    /// <summary>Tray menu: Quit. Ends the app; later window closes are no longer cancelled.</summary>
    public void Quit()
    {
        quitting = true;
        host.Exit();
    }
}
