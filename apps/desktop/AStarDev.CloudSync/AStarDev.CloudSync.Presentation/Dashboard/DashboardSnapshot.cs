using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Presentation.Providers;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.Dashboard;

/// <summary>Everything the dashboard shows at one moment, as raw values; <c>DashboardViewModel</c> localises and formats them.</summary>
/// <param name="Health">Overall health for the Trust Status card.</param>
/// <param name="Timestamps">Recent reconciliation, provider poll, and queue activity times.</param>
/// <param name="Sync">Progress through the current reconciliation and operation queue.</param>
/// <param name="Providers">Each connected provider with its health.</param>
/// <param name="Queue">Operation counts by status.</param>
/// <param name="Attention">Unresolved conflicts, errors, and warnings.</param>
/// <param name="Activities">Operations running now, each with its path.</param>
/// <param name="Events">Recent events, newest first.</param>
/// <param name="Setup">Whether an account is connected and folders are selected.</param>
internal sealed record DashboardSnapshot(
    SyncHealth Health,
    DashboardTimestamps Timestamps,
    SyncStatistics Sync,
    IReadOnlyList<(string Name, ProviderHealth Health)> Providers,
    QueueStatistics Queue,
    AttentionStatistics Attention,
    IReadOnlyList<(DashboardOperation Operation, string Path)> Activities,
    IReadOnlyList<DashboardEvent> Events,
    DashboardSetup Setup)
{
    /// <summary>Whether anything is still to be done: operations pending or running, items analysed below the total, or no completed sync check yet.</summary>
    public bool IsWorkOutstanding => Queue.Pending > 0 || Queue.Running > 0 || (Sync.ItemsTotal is Option<long>.Some total && Sync.ItemsAnalysed < total.Value) || Timestamps.LastReconciliation is not Option<DateTimeOffset>.Some;

    /// <summary>What the dashboard shows while the daemon link is down: nothing known, so unknown health, no stage, zero counts and empty lists. The view model shows those counts as unknown.</summary>
    public static DashboardSnapshot Disconnected { get; } = new(
        SyncHealth.Unknown,
        new(Option.None<DateTimeOffset>(), Option.None<DateTimeOffset>(), Option.None<DateTimeOffset>()),
        new(0, Option.None<long>(), Option.None<ReconciliationStage>(), Option.None<double>(), Option.None<TimeSpan>()),
        [],
        new(0, 0, 0, 0),
        new(0, 0, 0),
        [],
        [],
        DashboardSetup.Ready);

    /// <summary>Shows what the daemon reported, as reported.</summary>
    /// <param name="view">The daemon's dashboard. A total, throughput or estimate it does not know stays unknown; an event or operation name this version does not know is left out.</param>
    /// <returns>The snapshot. Health is setup required while no account or no folder is selected, otherwise critical when the provider is unhealthy, attention required when a conflict or an error waits, degraded when the provider needs the user, active while work is queued, running, unfinished or
    /// no reconciliation has completed yet, otherwise healthy.</returns>
    public static DashboardSnapshot From(DashboardView view)
        => new(
            HealthOf(view),
            new(
                Option.FromNullable(view.LastReconciliation),
                Option.FromNullable(view.LastProviderPoll),
                Option.FromNullable(view.LastQueueActivity)),
            new(
                view.ItemsAnalysed,
                Option.FromNullable(view.ItemsTotal),
                Option.FromNullable(view.Stage).Map(StageOf),
                Option.FromNullable(view.ItemsPerSecond),
                Option.FromNullable(view.EstimatedRemaining)),
            [.. view.Providers.Select(provider => (provider.Name, ProviderHealthOf(provider.Health)))],
            new(view.Pending, view.Running, view.Completed, view.Failed),
            new(view.Conflicts, view.Errors, view.Warnings),
            [.. view.Activities.Select(activity => (OperationOf(activity.Type), activity.Path))],
            [.. view.Events.Where(name => Enum.IsDefined(typeof(DashboardEvent), name)).Select(Enum.Parse<DashboardEvent>)],
            view.Setup);

    private static SyncHealth HealthOf(DashboardView view)
    {
        if (view.Setup != DashboardSetup.Ready) return SyncHealth.SetupRequired;
        if (view.ProviderHealth == ProviderHealthState.Unhealthy) return SyncHealth.Critical;
        if (view.Conflicts > 0 || view.Errors > 0) return SyncHealth.AttentionRequired;
        if (view.ProviderHealth == ProviderHealthState.Degraded) return SyncHealth.Degraded;

        return view.Pending > 0 || view.Running > 0 || view.ItemsAnalysed < view.ItemsTotal || view.LastReconciliation is null ? SyncHealth.Active : SyncHealth.Healthy;
    }

    // The daemon reports a provider row as degraded for one reason only: the account must sign in again.
    private static ProviderHealth ProviderHealthOf(ProviderHealthState health) => health switch
    {
        ProviderHealthState.Healthy => ProviderHealth.Healthy,
        ProviderHealthState.Degraded => ProviderHealth.AuthenticationRequired,
        _ => ProviderHealth.Error
    };

    private static ReconciliationStage StageOf(DashboardStage stage) => stage switch
    {
        DashboardStage.EnumerateLocalState => ReconciliationStage.EnumerateLocalState,
        DashboardStage.EnumerateRemoteState => ReconciliationStage.EnumerateRemoteState,
        DashboardStage.BuildKnownState => ReconciliationStage.BuildKnownState,
        DashboardStage.AnalyseChanges => ReconciliationStage.AnalyseChanges,
        DashboardStage.GenerateOperations => ReconciliationStage.GenerateOperations,
        _ => ReconciliationStage.ExecuteQueue
    };

    private static DashboardOperation OperationOf(string type) => type switch
    {
        "UploadFile" => DashboardOperation.Upload,
        "DownloadFile" => DashboardOperation.Download,
        "RenameRemote" or "RenameLocal" => DashboardOperation.Rename,
        _ => DashboardOperation.Delete
    };
}
