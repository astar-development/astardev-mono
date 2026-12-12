namespace AStarDev.Desktop.Notifications;

/// <summary>One desktop notification, as plain values the caller has already localised.</summary>
/// <param name="AppName">The application name the notification service shows beside it.</param>
/// <param name="ActionLabel">The label of the click action, such as "Open".</param>
/// <param name="Title">The summary line.</param>
/// <param name="Body">The body text.</param>
/// <param name="Urgency">How urgently the notification service should treat it.</param>
public sealed record DesktopNotification(string AppName, string ActionLabel, string Title, string Body, NotificationUrgency Urgency);

/// <summary>The freedesktop urgency of a notification.</summary>
public enum NotificationUrgency
{
    /// <summary>An ordinary notification that closes on its own.</summary>
    Normal,

    /// <summary>A notification that stays until the user acts on it.</summary>
    Critical
}
