using System.ComponentModel;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Notifications;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.UI.Tray;

/// <summary>
/// Connects the tray to pausing: keeps <see cref="TrayLifecycle.SyncPaused"/> in step with the daemon's status, unknown while the link is down, and sends <see cref="PauseSync"/> when the tray asks,
/// telling the user when that fails. Constructing it starts the listening, so resolve it once at startup.
/// </summary>
internal sealed class TraySyncPause
{
    private readonly ConnectionViewModel connection;
    private readonly TrayLifecycle tray;
    private readonly Func<IIpcClient> createClient;
    private readonly INotificationService notifications;
    private readonly ILocalisationService localisation;

    /// <summary>Starts following the daemon status and the tray's pause requests.</summary>
    /// <param name="connection">Holds the daemon's status.</param>
    /// <param name="tray">Asks for the pause and shows the state.</param>
    /// <param name="createClient">Creates the client each request is sent on.</param>
    /// <param name="notifications">Tells the user about a failure.</param>
    /// <param name="localisation">Supplies the text for a refusal without a message.</param>
    public TraySyncPause(ConnectionViewModel connection, TrayLifecycle tray, Func<IIpcClient> createClient, INotificationService notifications, ILocalisationService localisation)
    {
        this.connection = connection;
        this.tray = tray;
        this.createClient = createClient;
        this.notifications = notifications;
        this.localisation = localisation;
        connection.PropertyChanged += OnConnectionChanged;
        tray.PauseRequested += async (_, _) => await PauseAsync(CancellationToken.None);
        Apply();
    }

    /// <summary>Asks the daemon to pause syncing. A refusal or an unreachable daemon is raised as a notification; success shows through the daemon's events.</summary>
    /// <param name="cancellationToken">Cancelling abandons the wait and surfaces as <see cref="OperationCanceledException"/>.</param>
    public async Task PauseAsync(CancellationToken cancellationToken)
    {
        await using var client = createClient();
        var outcome = await client.ConnectAsync(cancellationToken).MapErrorAsync(ConnectFailure.From).BindAsync(_ => SendAsync(client, cancellationToken));

        // A new subject each time: every failed attempt is told, never folded into the one before.
        if (outcome is Fail<Unit, ConnectFailure> fail) notifications.Raise(new NotificationEvent(NotificationEventKind.SyncPauseFailed, Guid.NewGuid().ToString(), fail.Error.Message));
    }

    private async Task<Result<Unit, ConnectFailure>> SendAsync(IIpcClient client, CancellationToken cancellationToken)
        => (await client.SendAsync(new PauseSync(), cancellationToken).MapErrorAsync(ConnectFailure.From)).Bind(sent => sent.Outcome == CommandOutcome.Accepted ? Result.Success<Unit, ConnectFailure>(Unit.Instance) : Result.Failure<Unit, ConnectFailure>(ConnectFailure.Rejected(sent, localisation.Get(TrayText.PauseSync_Rejected))));

    private void OnConnectionChanged(object? sender, PropertyChangedEventArgs args)
    {
        if (args.PropertyName is nameof(ConnectionViewModel.State) or nameof(ConnectionViewModel.SyncStatus)) Apply();
    }

    private void Apply() => tray.SetSyncPaused(connection.State == ConnectionState.Connected ? connection.SyncStatus.Map(status => status.IsPaused) : Option.None<bool>());
}
