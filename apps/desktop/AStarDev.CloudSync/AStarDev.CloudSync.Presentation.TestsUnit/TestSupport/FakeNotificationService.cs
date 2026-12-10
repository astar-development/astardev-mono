using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class FakeNotificationService : INotificationService
{
    public IReadOnlyList<Notification> Active => [];

    public NotificationPreferences Preferences { get; set; } = NotificationPreferences.Default;

    public void Raise(NotificationEvent notificationEvent)
    {
    }

    public List<Notification> Opened { get; } = [];

    public Result<Unit, NavigationError> Open(Notification notification)
    {
        Opened.Add(notification);

        return new Ok<Unit, NavigationError>(Unit.Instance);
    }
}
