using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.Desktop.Notifications;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.Notifications;

/// <summary>Shows notifications on Linux desktops through <see cref="NotifySend"/>, localising each one first. Clicking a notification reports it as activated. A notification not clicked within ten seconds reports as not activated.
/// Other platforms report <see cref="NotifierUnavailable"/>.</summary>
/// <param name="localisation">Supplies the application name, action label and body text of each notification.</param>
internal sealed class NotifySendNotifier(ILocalisationService localisation) : IDesktopNotifier
{
    private static readonly TimeSpan clickTimeout = TimeSpan.FromSeconds(10);

    /// <inheritdoc/>
    public async Task<Result<bool, DesktopNotifierError>> ShowAsync(Notification notification, CancellationToken cancellationToken)
        => (await NotifySend.ShowAsync(Request(notification), clickTimeout, cancellationToken)).MapError(error => error switch
        {
            NotifySendUnavailable unavailable => (DesktopNotifierError)new NotifierUnavailable(unavailable.Reason),
            NotifySendFailed failed => new NotifierFailed(failed.Reason)
        });

    internal DesktopNotification Request(Notification notification)
        => new(
            localisation.Get(TrayText.ToolTip),
            localisation.Get(NotificationsText.OpenAction),
            notification.Title,
            localisation.Format(NotificationsText.Body, ("message", notification.Message), ("nextStep", notification.NextStep)),
            notification.Category is NotificationCategory.Error or NotificationCategory.Critical ? NotificationUrgency.Critical : NotificationUrgency.Normal);
}
