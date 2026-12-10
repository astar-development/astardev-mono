using System.Collections.Specialized;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Connection;
using AStarDev.CloudSync.Presentation.Localisation;
using AStarDev.CloudSync.Presentation.Notifications;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.Notifications;

/// <summary>
/// Turns what the daemon reports into the notifications doc 13 lists: conflict detected, authentication expired, initial crawl complete, sync scope complete and user action required.
/// Only the first of every <see cref="ScopeCompletionsPerNotification"/> completed scopes is announced, naming its account and folder when the daemon sent them; a scope of an account in <see cref="NotificationPreferences.FolderScannedMuted"/> is neither announced nor counted. Conflicts and
/// failures are always announced and are not counted.
/// Every other event, and every report that repeats a state already announced, raises nothing. Constructing it starts the listening, so resolve it once at startup.
/// </summary>
internal sealed class DaemonNotificationBridge
{
    private const int ScopeCompletionsPerNotification = 10;

    private readonly HashSet<Guid> expiredAccounts = [];
    private readonly ConnectionViewModel connection;
    private readonly AccountsViewModel accounts;
    private readonly INotificationService notifications;
    private readonly ILocalisationService localisation;
    private long scopesCompleted;

    /// <summary>Starts listening to the daemon events and to the account list.</summary>
    /// <param name="connection">Source of daemon events and of the previous activity of a job.</param>
    /// <param name="accounts">Source of accounts whose sign-in expired; each is announced once until it is listed as signed in again.</param>
    /// <param name="notifications">Receives the events to notify, and holds the accounts whose finished folders stay quiet.</param>
    /// <param name="localisation">Words the message that names a finished folder's account and folder.</param>
    public DaemonNotificationBridge(ConnectionViewModel connection, AccountsViewModel accounts, INotificationService notifications, ILocalisationService localisation)
    {
        this.connection = connection;
        this.accounts = accounts;
        this.notifications = notifications;
        this.localisation = localisation;
        connection.EventReceived += OnEvent;
        accounts.Accounts.CollectionChanged += OnAccountsChanged;
    }

    private void OnEvent(IEvent daemonEvent)
    {
        switch (daemonEvent)
        {
            case ConflictDetected detected:
                Raise(NotificationEventKind.ConflictDetected, detected.Conflict.ConflictId);
                break;
            case CrawlProgressChanged { Completed: true } progress:
                AnnounceScopeComplete(progress);
                break;
            case ActivityChanged changed:
                AnnounceActivity(changed.Activity, PreviousOf(changed.Activity));
                break;
        }
    }

    private void AnnounceScopeComplete(CrawlProgressChanged progress)
    {
        if (progress.AccountId is { } muted && notifications.Preferences.FolderScannedMuted.Contains(muted)) return;
        if (scopesCompleted++ % ScopeCompletionsPerNotification == 0) notifications.Raise(new NotificationEvent(NotificationEventKind.SyncScopeComplete, progress.RemoteRootId, ScopeMessage(progress)));
    }

    private Option<string> ScopeMessage(CrawlProgressChanged progress)
        => Option.FromNullable(accounts.Accounts.FirstOrDefault(card => card.Account.Id == progress.AccountId))
            .Bind(account => Option.FromNullable(progress.FolderPath).Map(path => localisation.Format(NotificationsText.SyncScopeComplete_Named, ("folder", FolderName(path)), ("account", account.DisplayName))));

    private string FolderName(string path) => path.Length == 0 ? localisation.Get(NotificationsText.SyncScopeComplete_WholeDrive) : path;

    private Option<ActivityView> PreviousOf(ActivityView activity) => Option.FromNullable(connection.Activities.FirstOrDefault(known => known.SyncJobId == activity.SyncJobId));

    private void AnnounceActivity(ActivityView current, Option<ActivityView> previous)
    {
        if (previous.Match(known => known.State == ActivityState.InitialIndexing, () => false) && current.State != ActivityState.InitialIndexing) Raise(NotificationEventKind.InitialCrawlComplete, current.SyncJobId);
        if (current.ActionRequired && !previous.Match(known => known.ActionRequired, () => false)) Raise(NotificationEventKind.UserActionRequired, current.SyncJobId);
    }

    private void OnAccountsChanged(object? sender, NotifyCollectionChangedEventArgs args)
    {
        foreach (var card in args.NewItems?.OfType<AccountCardViewModel>() ?? []) AnnounceIfExpired(card.Account);
    }

    private void AnnounceIfExpired(AccountView account)
    {
        if (account.State != AccountState.ReauthenticationRequired) expiredAccounts.Remove(account.Id);
        else if (expiredAccounts.Add(account.Id)) Raise(NotificationEventKind.AuthenticationExpired, account.Id);
    }

    private void Raise(NotificationEventKind kind, Guid subject) => notifications.Raise(new NotificationEvent(kind, subject.ToString()));
}
