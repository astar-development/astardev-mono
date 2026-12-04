using System.Windows.Input;
using AStarDev.CloudSync.UI.Localisation;
using AStarDev.CloudSync.UI.Navigation;
using AStarDev.FunctionalParadigm;
using CommunityToolkit.Mvvm.Input;
using AStarDev.CloudSync.UI.Connection;
using AStarDev.CloudSync.UI.Presentation;
using AStarDev.CloudSync.UI.Home;

namespace AStarDev.CloudSync.UI.Dashboard;

/// <summary>
/// The trust dashboard of doc 17: health, progress, providers, queue, attention, activity and events, in that order. Values come from an <see cref="IDashboardSource"/>: read when the daemon link comes up, then replaced by each <c>DashboardChanged</c> event.
/// While the link is down, or before the first read, it shows <see cref="DashboardSnapshot.Disconnected"/> and <see cref="DisconnectedNotice"/>, never the last values. The conflict count is the live number of conflicts the connection holds.
/// </summary>
internal sealed class DashboardViewModel : ViewModelBase, IScreen, IDisposable
{
    private readonly ILocalisationService localisation;
    private readonly ICultureService culture;
    private readonly Func<INavigationService> navigation;
    private readonly IDashboardSource source;
    private readonly ConnectionViewModel connection;
    private readonly CancellationTokenSource lifetime = new();
    private Option<DashboardSnapshot> shown = Option.None<DashboardSnapshot>();

    /// <summary>Creates the dashboard and starts following the daemon link, its conflicts and its pushed changes.</summary>
    /// <param name="localisation">Supplies every text.</param>
    /// <param name="culture">Formats numbers and times.</param>
    /// <param name="navigation">Resolves the navigation service on use; a direct dependency would be a DI cycle.</param>
    /// <param name="source">Where the snapshot is read from each time the link comes up.</param>
    /// <param name="connection">The daemon link: its state decides whether values are shown, its pushed events change them, and its conflicts give the conflict count.</param>
    public DashboardViewModel(ILocalisationService localisation, ICultureService culture, Func<INavigationService> navigation, IDashboardSource source, ConnectionViewModel connection)
    {
        this.localisation = localisation;
        this.culture = culture;
        this.navigation = navigation;
        this.source = source;
        this.connection = connection;
        connection.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(ConnectionViewModel.State)) OnLinkChanged();
            if (args.PropertyName == nameof(ConnectionViewModel.ConflictsTotal)) OnPropertyChanged(nameof(ConflictsText));
            if (args.PropertyName == nameof(ConnectionViewModel.Queue)) OnPropertyChanged(nameof(AccountsRunning));
            if (args.PropertyName == nameof(ConnectionViewModel.SyncStatus)) OnPropertyChanged(nameof(IsSyncPaused));
        };
        connection.EventReceived += OnEvent;
        OnLinkChanged();
    }

    private DashboardSnapshot snapshot => shown is Option<DashboardSnapshot>.Some some ? some.Value : DashboardSnapshot.Disconnected;

    /// <inheritdoc/>
    public ScreenId Id => ScreenId.Dashboard;

    /// <inheritdoc/>
    public string Title => localisation.Get(DashboardText.Title);

    /// <inheritdoc/>
    public string Glyph => localisation.Get(DashboardText.Glyph);

    /// <summary>Says the daemon is not connected, so the values are not current.</summary>
    public string DisconnectedNotice => localisation.Get(DashboardText.Disconnected);

    /// <summary>Whether the connected daemon reports syncing as paused. The view shows <see cref="PausedNotice"/> then.</summary>
    public bool IsSyncPaused => connection.State == ConnectionState.Connected && connection.SyncStatus is Option<IPC.SyncStatusView>.Some { Value.IsPaused: true };

    /// <summary>Says that syncing is paused.</summary>
    public string PausedNotice => localisation.Get(DashboardText.Paused);

    /// <summary>Whether the daemon values are missing: the link is down, or its first snapshot has not arrived. The view shows <see cref="DisconnectedNotice"/> then.</summary>
    public bool IsDisconnected => shown is not Option<DashboardSnapshot>.Some;

    /// <summary>Whether sync cannot run yet because no account is connected or no folder is selected. The view then shows <see cref="SetupNotice"/> in place of the sync progress.</summary>
    public bool IsSetupNeeded => !IsDisconnected && snapshot.Setup != IPC.DashboardSetup.Ready;

    /// <summary>Whether the sync progress is meaningful, which is the opposite of <see cref="IsSetupNeeded"/>.</summary>
    public bool IsSetupComplete => !IsSetupNeeded;

    /// <summary>Tells the user what to do next: connect an account, or select folders to sync.</summary>
    public string SetupNotice => localisation.Get(snapshot.Setup == IPC.DashboardSetup.NoAccount ? DashboardText.Setup_NoAccount : DashboardText.Setup_NoFolders);

    /// <summary>Text of the button that opens the Providers screen, where accounts are connected and folders selected.</summary>
    public string SetupActionText => localisation.Get(DashboardText.Setup_Action);

    /// <summary>Headline, summary, colour and icon of the Trust Status card.</summary>
    public SyncHealthPresentation Health => SyncHealthPresentation.For(snapshot.Health, localisation);

    /// <summary>Whether sync has stopped. The view then offers <see cref="OpenActivityCommand"/> beside the Trust Status summary, which points the user at the activity view.</summary>
    public bool IsCritical => snapshot.Health == SyncHealth.Critical;

    /// <summary>When the last reconciliation succeeded, as a labelled time.</summary>
    public string LastReconciliationText => Time(DashboardText.Trust_LastReconciliation, snapshot.Timestamps.LastReconciliation);

    /// <summary>When a provider was last polled, as a labelled time.</summary>
    public string LastProviderPollText => Time(DashboardText.Trust_LastProviderPoll, snapshot.Timestamps.LastProviderPoll);

    /// <summary>When an operation last completed, as a labelled time.</summary>
    public string LastQueueActivityText => Time(DashboardText.Trust_LastQueueActivity, snapshot.Timestamps.LastQueueActivity);

    /// <summary>Heading of the Sync Progress card.</summary>
    public string ProgressHeading => localisation.Get(DashboardText.Progress_Heading);

    /// <summary>Items done out of the total: "183,442 / 702,144 items analysed" while indexing, "70 / 607 items synced" afterwards.</summary>
    public string ItemsAnalysedText => localisation.Format(snapshot.Sync.Stage is Option<ReconciliationStage>.Some { Value: ReconciliationStage.EnumerateRemoteState } ? DashboardText.Progress_ItemsAnalysed : DashboardText.Progress_ItemsSynced, ("done", snapshot.Sync.ItemsAnalysed), ("total", snapshot.Sync.ItemsTotal));

    /// <summary>Share of items analysed, 0 to 100; 0 while the total is unknown (zero).</summary>
    public double ProgressPercent => snapshot.Sync.ItemsTotal == 0 ? 0 : Math.Min(100, 100d * snapshot.Sync.ItemsAnalysed / snapshot.Sync.ItemsTotal);

    /// <summary>The pipeline stage running now, in words.</summary>
    public string PhaseText => localisation.Format(DashboardText.Progress_Phase, ("phase", snapshot.Sync.Stage is Option<ReconciliationStage>.Some stage ? localisation.Get(LocalisationKey.From($"Dashboard.Stage.{stage.Value}")) : localisation.Get(DashboardText.Stage_None)));

    /// <summary>Items per second to one decimal place, so a rate below one item a second still shows.</summary>
    public string ThroughputText => localisation.Format(DashboardText.Progress_Throughput, ("rate", snapshot.Sync.ItemsPerSecond.ToString("N1", culture.Culture)));

    /// <summary>Estimated time left: whole minutes under an hour, then hours and minutes, then from a day days and hours. A part that is zero is left out. While unknown it says it is being calculated if work is outstanding and setup is complete, otherwise zero minutes.</summary>
    public string EstimatedRemainingText => localisation.Format(DashboardText.Progress_Remaining, ("time", snapshot.Sync.EstimatedRemaining switch
    {
        Option<TimeSpan>.Some known => Duration((long)known.Value.TotalMinutes),
        _ when snapshot.Setup == IPC.DashboardSetup.Ready && snapshot.IsWorkOutstanding => localisation.Get(DashboardText.Progress_Calculating),
        _ => Duration(0)
    }));

    /// <summary>The six pipeline stages in order, each marked done, running or pending.</summary>
    public IReadOnlyList<PipelineStageRow> Stages => [.. Enum.GetValues<ReconciliationStage>().Select(StageRow)];

    /// <summary>Heading of the Providers card.</summary>
    public string ProvidersHeading => localisation.Get(DashboardText.Providers_Heading);

    /// <summary>Each provider with its health as colour, icon and text.</summary>
    public IReadOnlyList<StatusIndicatorViewModel> Providers => [.. snapshot.Providers.Select(ProviderRow)];

    /// <summary>Heading of the Queue card.</summary>
    public string QueueHeading => localisation.Get(DashboardText.Queue_Heading);

    /// <summary>Operations waiting to start.</summary>
    public string PendingText => Count(DashboardText.Queue_Pending, snapshot.Queue.Pending);

    /// <summary>Operations executing now.</summary>
    public string RunningText => Count(DashboardText.Queue_Running, snapshot.Queue.Running);

    /// <summary>Each account's running operations against its limit, from the queue the daemon pushes with <c>QueueChanged</c>, in the order the daemon reported the accounts; <see cref="RunningText"/> stays the total. Empty while <see cref="IsDisconnected"/>.</summary>
    public IReadOnlyList<string> AccountsRunning => IsDisconnected ? [] : [.. connection.Queue.Accounts.Select(AccountRunningText)];

    /// <summary>Operations finished.</summary>
    public string CompletedText => Count(DashboardText.Queue_Completed, snapshot.Queue.Completed);

    /// <summary>Operations that failed.</summary>
    public string FailedText => Count(DashboardText.Queue_Failed, snapshot.Queue.Failed);

    /// <summary>Heading of the Attention Required card, which is always shown, even at zero.</summary>
    public string AttentionHeading => localisation.Get(DashboardText.Attention_Heading);

    /// <summary>Conflict count, shown even when zero: the conflicts waiting for the user, deferred ones included, kept current as the daemon reports them.</summary>
    public string ConflictsText => Count(DashboardText.Attention_Conflicts, connection.ConflictsTotal);

    /// <summary>Error count, shown even when zero.</summary>
    public string ErrorsText => Count(DashboardText.Attention_Errors, snapshot.Attention.Errors);

    /// <summary>Warning count, shown even when zero.</summary>
    public string WarningsText => Count(DashboardText.Attention_Warnings, snapshot.Attention.Warnings);

    /// <summary>Heading of the Current Activity card.</summary>
    public string ActivityHeading => localisation.Get(DashboardText.Activity_Heading);

    /// <summary>The operations running now, each as "Download: path".</summary>
    public IReadOnlyList<string> Activities => [.. snapshot.Activities.Select(activity => localisation.Format(DashboardText.Activity_Row, ("operation", localisation.Get(LocalisationKey.From($"Dashboard.Operation.{activity.Operation}"))), ("path", activity.Path)))];

    /// <summary>Heading of the Recent Events card.</summary>
    public string EventsHeading => localisation.Get(DashboardText.Events_Heading);

    /// <summary>Recent events in words, newest first.</summary>
    public IReadOnlyList<string> Events => [.. snapshot.Events.Select(item => localisation.Get(LocalisationKey.From($"Dashboard.Event.{item}")))];

    /// <summary>Text of the button that opens the Conflicts screen.</summary>
    public string OpenConflictsText => localisation.Get(DashboardText.Open_Conflicts);

    /// <summary>Text of the button that opens the Queue screen.</summary>
    public string OpenQueueText => localisation.Get(DashboardText.Open_Queue);

    /// <summary>Text of the button that opens the Providers screen.</summary>
    public string OpenProvidersText => localisation.Get(DashboardText.Open_Providers);

    /// <summary>Text of the button that opens the Activity screen.</summary>
    public string OpenActivityText => localisation.Get(DashboardText.Open_Activity);

    /// <summary>Opens the Providers screen from the setup notice.</summary>
    public ICommand OpenSetupCommand => OpenProvidersCommand;

    /// <summary>Opens the Conflicts screen.</summary>
    public ICommand OpenConflictsCommand => new RelayCommand(() => navigation().Navigate(ScreenId.Conflicts));

    /// <summary>Opens the Queue screen.</summary>
    public ICommand OpenQueueCommand => new RelayCommand(() => navigation().Navigate(ScreenId.Queue));

    /// <summary>Opens the Providers screen.</summary>
    public ICommand OpenProvidersCommand => new RelayCommand(() => navigation().Navigate(ScreenId.Providers));

    /// <summary>Opens the Activity screen, where recent events are listed in full.</summary>
    public ICommand OpenActivityCommand => new RelayCommand(() => navigation().Navigate(ScreenId.Activity));

    /// <inheritdoc/>
    public void Dispose() => lifetime.Cancel(); // Not disposed: a late link change still reads lifetime.Token.

    internal async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (await source.GetSnapshotAsync(cancellationToken) is Ok<DashboardSnapshot, IPC.IpcError> read && !cancellationToken.IsCancellationRequested && shown is not Option<DashboardSnapshot>.Some) Show(read.Value);
    }

    private void OnLinkChanged()
    {
        if (connection.State == ConnectionState.Connected) _ = RefreshAsync(lifetime.Token);
        else Show(Option.None<DashboardSnapshot>());
    }

    private void OnEvent(IPC.IEvent received)
    {
        if (received is IPC.DashboardChanged changed && connection.State == ConnectionState.Connected) Show(DashboardSnapshot.From(changed.Dashboard));
    }

    private void Show(DashboardSnapshot next) => Show(Option.Some(next));

    private void Show(Option<DashboardSnapshot> next)
    {
        shown = next;
        OnPropertyChanged(string.Empty);
    }

    private string Time(LocalisationKey key, Option<DateTimeOffset> value) => localisation.Format(key, ("time", value is Option<DateTimeOffset>.Some at ? culture.FormatTime(at.Value.ToLocalTime()) : localisation.Get(DashboardText.Time_None)));

    private string Count(LocalisationKey key, long value) => localisation.Format(key, ("count", value));

    private string AccountRunningText(IPC.AccountRunningView account)
        => localisation.Format(DashboardText.Queue_AccountRunning, ("name", account.DisplayName), ("running", account.Running), ("limit", account.MaxConcurrentOperations));

    private StatusIndicatorViewModel ProviderRow((string Name, SyncHealth Health) provider)
    {
        var level = SyncHealthPresentation.LevelOf(provider.Health);

        return new StatusIndicatorViewModel(level, localisation.Format(DashboardText.Providers_Row, ("name", provider.Name), ("health", localisation.Get(LocalisationKey.From($"Common.Trust.{level}")))));
    }

    private bool IsDrained(ReconciliationStage stage) => stage == ReconciliationStage.ExecuteQueue && snapshot.Queue.Pending == 0 && snapshot.Queue.Running == 0;

    private PipelineStageRow StageRow(ReconciliationStage stage)
    {
        var current = snapshot.Sync.Stage is Option<ReconciliationStage>.Some some ? (ReconciliationStage?)some.Value : null;
        var state = current is null ? "Pending" : stage.CompareTo(current.Value) switch
        {
            < 0 => "Done",
            0 => IsDrained(stage) ? "Done" : "Running",
            _ => "Pending"
        };

        return new PipelineStageRow(localisation.Get(LocalisationKey.From($"Dashboard.Stage.{stage}")), localisation.Get(LocalisationKey.From($"Dashboard.StageState.{state}")), stage == current);
    }

    private string Duration(long minutes) => minutes switch
    {
        < 60 => DurationCount(minutes, DashboardText.Duration_Minute, DashboardText.Duration_Minutes),
        < 1440 => WithRemainder(DurationCount(minutes / 60, DashboardText.Duration_Hour, DashboardText.Duration_Hours), minutes % 60, DashboardText.Duration_Minute, DashboardText.Duration_Minutes),
        _ => WithRemainder(DurationCount(minutes / 1440, DashboardText.Duration_Day, DashboardText.Duration_Days), minutes % 1440 / 60, DashboardText.Duration_Hour, DashboardText.Duration_Hours)
    };

    private string WithRemainder(string whole, long remainder, LocalisationKey singular, LocalisationKey plural) => remainder == 0 ? whole : $"{whole} {DurationCount(remainder, singular, plural)}";

    private string DurationCount(long count, LocalisationKey singular, LocalisationKey plural) => localisation.Format(count == 1 ? singular : plural, ("count", count.ToString("N0", culture.Culture)));
}
