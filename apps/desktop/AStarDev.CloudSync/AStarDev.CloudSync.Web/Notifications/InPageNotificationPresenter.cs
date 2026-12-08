using System.Collections.ObjectModel;
using AStarDev.CloudSync.Presentation.Notifications;

namespace AStarDev.CloudSync.Web.Notifications;

/// <summary>Shows notifications inside the page only: a browser tab has no tray and no desktop notifier. One per circuit.</summary>
internal sealed class InPageNotificationPresenter : INotificationPresenter
{
    /// <summary>The notifications on show, newest last, until the user dismisses them.</summary>
    public ObservableCollection<Notification> Shown { get; } = [];

    /// <inheritdoc />
    public void Present(Notification notification) => Shown.Add(notification);

    /// <summary>Removes <paramref name="notification"/> from the page.</summary>
    /// <param name="notification">The notification the user closed.</param>
    public void Dismiss(Notification notification) => Shown.Remove(notification);
}
