namespace AStarDev.WallhavenScraper.Tray;

/// <summary>The rules of the tray, as in the CloudSync UI: closing the window hides it, and only <see cref="Quit"/> ends the app.</summary>
/// <param name="hideWindow">Hides the main window.</param>
/// <param name="showWindow">Shows and activates the main window.</param>
/// <param name="exit">Ends the app through its usual shutdown path.</param>
internal sealed class TrayLifecycle(Action hideWindow, Action showWindow, Action exit)
{
    private bool quitting;

    /// <summary>Call when the user closes the main window.</summary>
    /// <returns><see langword="true"/> when the close must be cancelled because the window was hidden to the tray; <see langword="false"/> once <see cref="Quit"/> was chosen.</returns>
    public bool HandleWindowClosing()
    {
        if (quitting) return false;

        hideWindow();

        return true;
    }

    /// <summary>Tray menu Show, or a click on the icon: shows and activates the window.</summary>
    public void Show() => showWindow();

    /// <summary>Tray menu Quit: ends the app; later window closes are no longer cancelled.</summary>
    public void Quit()
    {
        quitting = true;
        exit();
    }
}
