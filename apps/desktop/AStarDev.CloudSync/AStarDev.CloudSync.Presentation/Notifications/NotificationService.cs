using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Navigation;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Notifications;

/// <summary>The default <see cref="INotificationService"/>.</summary>
/// <param name="presenter">Shows what is not suppressed.</param>
/// <param name="open">Brings the user interface forward and navigates to a notification's target.</param>
/// <param name="localisation">Supplies every text.</param>
/// <param name="clock">Measures the aggregation window.</param>
/// <param name="window">How long a repeat of a presented event is folded into it.</param>
internal sealed class NotificationService(INotificationPresenter presenter, Func<NotificationTarget, Result<Unit, NavigationError>> open, ILocalisationService localisation, TimeProvider clock, TimeSpan window) : INotificationService
{
    private readonly Dictionary<string, (Notification Notification, DateTimeOffset At)> active = [];

    /// <inheritdoc/>
    public NotificationPreferences Preferences { get; set; } = NotificationPreferences.Default;

    /// <inheritdoc/>
    public IReadOnlyList<Notification> Active => [.. active.Values.OrderBy(entry => entry.At).Select(entry => entry.Notification)];

    /// <inheritdoc/>
    public void Raise(NotificationEvent notificationEvent)
    {
        if (IsMuted(notificationEvent.Kind)) return;

        var key = $"{notificationEvent.Kind}:{notificationEvent.SubjectId}";
        var now = clock.GetUtcNow();
        if (active.TryGetValue(key, out var existing) && now - existing.At <= window)
        {
            active[key] = (Build(notificationEvent, key, existing.Notification.Count + 1), existing.At);

            return;
        }

        var notification = Build(notificationEvent, key, 1);
        active[key] = (notification, now);
        presenter.Present(notification);
    }

    /// <inheritdoc/>
    public Result<Unit, NavigationError> Open(Notification notification) => open(notification.Target);

    private bool IsMuted(NotificationEventKind kind) => kind switch
    {
        NotificationEventKind.SyncSucceeded => !Preferences.Completion,
        NotificationEventKind.ConflictDetected => !Preferences.Conflicts,
        NotificationEventKind.ItemFailed or NotificationEventKind.AuthenticationExpired => !Preferences.Errors,
        _ => false
    };

    private Notification Build(NotificationEvent notificationEvent, string key, int count)
    {
        var kind = notificationEvent.Kind;
        var message = notificationEvent.Message.GetValueOrDefault(localisation.Get(LocalisationKey.From($"Notifications.{kind}.Message")));
        var shown = count > 1 ? localisation.Format(NotificationsText.Repeated, ("message", message), ("count", count)) : message;

        return new Notification(CategoryOf(kind), key, localisation.Get(LocalisationKey.From($"Notifications.{kind}.Title")), shown, localisation.Get(LocalisationKey.From($"Notifications.{kind}.NextStep")), TargetOf(notificationEvent), count);
    }

    private static NotificationCategory CategoryOf(NotificationEventKind kind) => kind switch
    {
        NotificationEventKind.SyncSucceeded => NotificationCategory.Informational,
        NotificationEventKind.ProviderConnected => NotificationCategory.Informational,
        NotificationEventKind.SyncProgress => NotificationCategory.Progress,
        NotificationEventKind.AuthenticationExpiring => NotificationCategory.Warning,
        NotificationEventKind.ConflictDetected => NotificationCategory.Conflict,
        NotificationEventKind.ItemFailed => NotificationCategory.Error,
        NotificationEventKind.AuthenticationExpired => NotificationCategory.Error,
        NotificationEventKind.InitialCrawlComplete => NotificationCategory.Informational,
        NotificationEventKind.SyncScopeComplete => NotificationCategory.Informational,
        NotificationEventKind.UserActionRequired => NotificationCategory.Warning,
        NotificationEventKind.SyncPauseFailed => NotificationCategory.Error,
        NotificationEventKind.SyncResumeFailed => NotificationCategory.Error,
        NotificationEventKind.SyncResumePartial => NotificationCategory.Error,
        _ => NotificationCategory.Critical
    };

    private static NotificationTarget TargetOf(NotificationEvent notificationEvent) => notificationEvent.Kind switch
    {
        NotificationEventKind.SyncSucceeded => new NotificationTarget(ScreenId.Activity, notificationEvent.SubjectId),
        NotificationEventKind.ProviderConnected => new NotificationTarget(ScreenId.Providers, notificationEvent.SubjectId),
        NotificationEventKind.SyncProgress => new NotificationTarget(ScreenId.Activity, notificationEvent.SubjectId),
        NotificationEventKind.AuthenticationExpiring => new NotificationTarget(ScreenId.Providers, notificationEvent.SubjectId),
        NotificationEventKind.ConflictDetected => new NotificationTarget(ScreenId.Conflicts, notificationEvent.SubjectId),
        NotificationEventKind.ItemFailed => new NotificationTarget(ScreenId.Activity, notificationEvent.SubjectId),
        NotificationEventKind.AuthenticationExpired => new NotificationTarget(ScreenId.Providers, notificationEvent.SubjectId),
        NotificationEventKind.InitialCrawlComplete => new NotificationTarget(ScreenId.Activity, notificationEvent.SubjectId),
        NotificationEventKind.SyncScopeComplete => new NotificationTarget(ScreenId.Activity, null),
        NotificationEventKind.UserActionRequired => new NotificationTarget(ScreenId.Activity, notificationEvent.SubjectId),
        _ => new NotificationTarget(ScreenId.Dashboard, null)
    };
}
