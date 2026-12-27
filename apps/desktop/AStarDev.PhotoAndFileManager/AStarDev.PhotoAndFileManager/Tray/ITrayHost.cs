namespace AStarDev.PhotoAndFileManager.Tray;

/// <summary>The main window and desktop lifetime as the tray sees them, so the tray rules run without a display.</summary>
internal interface ITrayHost
{
    /// <summary>Shows the window and brings it to the front. Safe to call while it is already visible.</summary>
    void Show();

    /// <summary>Hides the window without closing it. Safe to call while it is already hidden.</summary>
    void Hide();

    /// <summary>Shuts the application down.</summary>
    void Exit();
}
