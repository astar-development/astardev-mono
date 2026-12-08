using AStarDev.CloudSync.IPC;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.Presentation.TestsUnit.TestSupport;

internal sealed class FakeIpcClient(List<string> calls, bool available) : IIpcClient
{
    private readonly TaskCompletionSource disconnected = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static readonly Guid KnownAccount = new("11111111-1111-1111-1111-111111111111");

    public Result<CommandResult, IpcError> CommandReply { get; set; } = new Ok<CommandResult, IpcError>(new CommandResult(CommandOutcome.Accepted, AccountId: KnownAccount));

    public Result<RemoteRootSummaryView, IpcError> SummaryReply { get; init; } = new Ok<RemoteRootSummaryView, IpcError>(new RemoteRootSummaryView(0));

    public Result<AccountsView, IpcError> AccountsReply { get; init; } = new Ok<AccountsView, IpcError>(new AccountsView([]));

    public Func<GetRemoteFolders, Result<RemoteFoldersView, IpcError>> FoldersReply { get; init; } = _ => new Ok<RemoteFoldersView, IpcError>(new RemoteFoldersView(0, []));

    public Result<SyncJobsView, IpcError> JobsReply { get; init; } = new Ok<SyncJobsView, IpcError>(new SyncJobsView([]));

    public Func<GetSyncScopes, Result<SyncScopesView, IpcError>> ScopesReply { get; init; } = _ => new Ok<SyncScopesView, IpcError>(new SyncScopesView([], []));

    public Result<ActivitiesView, IpcError> ActivitiesReply { get; init; } = new Ok<ActivitiesView, IpcError>(new ActivitiesView([]));

    public Result<SyncStatusView, IpcError> SyncStatusReply { get; init; } = new Ok<SyncStatusView, IpcError>(new SyncStatusView(ProviderHealthState.Healthy, 0, 0, null));

    public Result<HistoryView, IpcError> HistoryReply { get; set; } = new Ok<HistoryView, IpcError>(new HistoryView([]));

    public Result<QueueView, IpcError> QueueReply { get; set; } = new Ok<QueueView, IpcError>(new QueueView(0, 0, 0, 0, [], []));

    public Result<DeadLettersView, IpcError> DeadLettersReply { get; set; } = new Ok<DeadLettersView, IpcError>(new DeadLettersView(0, []));

    public Func<GetConflicts, Result<ConflictsView, IpcError>> ConflictsReply { get; set; } = _ => new Ok<ConflictsView, IpcError>(new ConflictsView(0, []));

    public Func<GetLogs, Result<LogsView, IpcError>> LogsReply { get; set; } = _ => new Ok<LogsView, IpcError>(new LogsView([]));

    public Func<GetClassificationTerms, Result<ClassificationTermsView, IpcError>> ClassificationTermsReply { get; set; } = _ => new Ok<ClassificationTermsView, IpcError>(new ClassificationTermsView([], [], 0));

    public Func<GetClassificationSuggestions, Result<ClassificationSuggestionsView, IpcError>> SuggestionsReply { get; set; } = _ => new Ok<ClassificationSuggestionsView, IpcError>(new ClassificationSuggestionsView([], 0));

    public Result<ReclassifyStatusView, IpcError> ReclassifyStatusReply { get; set; } = new Ok<ReclassifyStatusView, IpcError>(new ReclassifyStatusView(false, 0, null));

    public Func<GetTermFiles, Result<TermFilesView, IpcError>> TermFilesReply { get; set; } = _ => new Ok<TermFilesView, IpcError>(new TermFilesView(0, []));

    public Func<SearchFiles, Result<FileSearchView, IpcError>> SearchReply { get; set; } = _ => new Ok<FileSearchView, IpcError>(new FileSearchView(0, []));

    public Func<GetDuplicateGroups, Result<DuplicateGroupsView, IpcError>> DuplicateGroupsReply { get; set; } = _ => new Ok<DuplicateGroupsView, IpcError>(new DuplicateGroupsView(0, 0, 0, []));

    public Func<GetDuplicateCopies, Result<DuplicateCopiesView, IpcError>> DuplicateCopiesReply { get; set; } = _ => new Ok<DuplicateCopiesView, IpcError>(new DuplicateCopiesView(0, []));

    public Result<DuplicateRemovalSupportView, IpcError> DuplicateRemovalSupportReply { get; set; } = new Ok<DuplicateRemovalSupportView, IpcError>(new DuplicateRemovalSupportView(DuplicateRemovalSupport.Available));

    public Func<GetDuplicateRemoval, Result<DuplicateRemovalView, IpcError>> DuplicateRemovalReply { get; set; } = _ => new Ok<DuplicateRemovalView, IpcError>(new DuplicateRemovalView([]));

    public Result<SearchCategoriesView, IpcError> SearchCategoriesReply { get; set; } = new Ok<SearchCategoriesView, IpcError>(new SearchCategoriesView([]));

    public Func<GetTraces, Result<TracesView, IpcError>> TracesReply { get; set; } = _ => new Ok<TracesView, IpcError>(new TracesView([]));

    public Result<DiagnosticsView, IpcError> DiagnosticsReply { get; set; } = new Ok<DiagnosticsView, IpcError>(new DiagnosticsView(DaemonState.Running, "1.0.0", DateTimeOffset.UnixEpoch, []));

    public Result<DriveInfoView, IpcError> DriveInfoReply { get; set; } = new Ok<DriveInfoView, IpcError>(new DriveInfoView(0, 0, 0, null));

    public Func<GetMetrics, Result<MetricsView, IpcError>> MetricsReply { get; set; } = _ => new Ok<MetricsView, IpcError>(new MetricsView([]));

    public Result<ProvidersView, IpcError> ProvidersReply { get; set; } = new Ok<ProvidersView, IpcError>(new ProvidersView([], []));

    public Func<GetAudit, Result<AuditView, IpcError>> AuditReply { get; set; } = _ => new Ok<AuditView, IpcError>(new AuditView(0, []));

    public Func<IQuery<ExportView>, Result<ExportView, IpcError>> ExportReply { get; set; } = _ => new Ok<ExportView, IpcError>(new ExportView(""));

    public Func<ExportClassification, Result<ClassificationExportPartView, IpcError>> ClassificationExportReply { get; set; } = _ => new Ok<ClassificationExportPartView, IpcError>(new ClassificationExportPartView([], 1));

    public Result<ClassificationImportSummaryView, IpcError> ImportSummaryReply { get; set; } = new Ok<ClassificationImportSummaryView, IpcError>(new ClassificationImportSummaryView(0, 0));

    public Result<SettingsView, IpcError> SettingsReply { get; set; } = new Ok<SettingsView, IpcError>(new SettingsView(new Dictionary<string, string>()));

    public List<GetRemoteFolders> FolderQueries { get; } = [];

    private readonly List<Delegate> eventHandlers = [];

    public List<ICommand> Sent { get; } = [];

    public TaskCompletionSource? HoldCommand { get; init; }

    public TaskCompletionSource? HoldQuery { get; init; }

    public bool AnswerHeldQueryDespiteCancellation { get; init; }

    public Queue<DaemonStatusView> StatusReplies { get; } = [];

    public static DaemonStatusView Status { get; } = new(DaemonState.Running, "1.0.0", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero));

    public Task Disconnected => disconnected.Task;

    public void Drop() => disconnected.TrySetResult();

    public Task<Result<Unit, IpcError>> ConnectAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        calls.Add("connect");

        return Task.FromResult<Result<Unit, IpcError>>(available
            ? new Ok<Unit, IpcError>(Unit.Instance)
            : new Fail<Unit, IpcError>(new ConnectionFailed("no daemon")));
    }

    public async Task<Result<CommandResult, IpcError>> SendAsync(ICommand command, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        calls.Add("send");
        Sent.Add(command);
        if (HoldCommand is not null) await HoldCommand.Task.WaitAsync(cancellationToken);

        return CommandReply;
    }

    public async Task<Result<TResult, IpcError>> QueryAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        calls.Add("query");
        if (HoldQuery is not null) await HoldQuery.Task.WaitAsync(AnswerHeldQueryDespiteCancellation ? CancellationToken.None : cancellationToken);

        return query switch
        {
            GetRemoteRootSummary => (Result<TResult, IpcError>)(object)SummaryReply,
            GetAccounts => (Result<TResult, IpcError>)(object)AccountsReply,
            GetSyncJobs => (Result<TResult, IpcError>)(object)JobsReply,
            GetActivities => (Result<TResult, IpcError>)(object)ActivitiesReply,
            GetDeadLetters => (Result<TResult, IpcError>)(object)DeadLettersReply,
            GetSyncStatus => (Result<TResult, IpcError>)(object)SyncStatusReply,
            GetQueue => (Result<TResult, IpcError>)(object)QueueReply,
            GetHistory => (Result<TResult, IpcError>)(object)HistoryReply,
            GetConflicts conflicts => (Result<TResult, IpcError>)(object)ConflictsReply(conflicts),
            ExportHistory or ExportAudit => (Result<TResult, IpcError>)(object)ExportReply((IQuery<ExportView>)query),
            GetAudit audit => (Result<TResult, IpcError>)(object)AuditReply(audit),
            GetLogs logs => (Result<TResult, IpcError>)(object)LogsReply(logs),
            GetClassificationTerms terms => (Result<TResult, IpcError>)(object)ClassificationTermsReply(terms),
            GetClassificationSuggestions suggestions => (Result<TResult, IpcError>)(object)SuggestionsReply(suggestions),
            GetReclassifyStatus => (Result<TResult, IpcError>)(object)ReclassifyStatusReply,
            ExportClassification export => (Result<TResult, IpcError>)(object)ClassificationExportReply(export),
            GetClassificationImportSummary => (Result<TResult, IpcError>)(object)ImportSummaryReply,
            GetTermFiles files => (Result<TResult, IpcError>)(object)TermFilesReply(files),
            SearchFiles search => (Result<TResult, IpcError>)(object)SearchReply(search),
            GetSearchCategories => (Result<TResult, IpcError>)(object)SearchCategoriesReply,
            GetDuplicateGroups groups => (Result<TResult, IpcError>)(object)DuplicateGroupsReply(groups),
            GetDuplicateCopies copies => (Result<TResult, IpcError>)(object)DuplicateCopiesReply(copies),
            GetDuplicateRemovalSupport => (Result<TResult, IpcError>)(object)DuplicateRemovalSupportReply,
            GetDuplicateRemoval removal => (Result<TResult, IpcError>)(object)DuplicateRemovalReply(removal),
            GetTraces traces => (Result<TResult, IpcError>)(object)TracesReply(traces),
            GetDiagnostics => (Result<TResult, IpcError>)(object)DiagnosticsReply,
            GetDriveInfo => (Result<TResult, IpcError>)(object)DriveInfoReply,
            GetProviders => (Result<TResult, IpcError>)(object)ProvidersReply,
            GetMetrics metrics => (Result<TResult, IpcError>)(object)MetricsReply(metrics),
            GetSettings => (Result<TResult, IpcError>)(object)SettingsReply,
            GetSyncScopes scopes => (Result<TResult, IpcError>)(object)ScopesReply(scopes),
            GetRemoteFolders folders => (Result<TResult, IpcError>)(object)Record(folders),
            GetDaemonStatus => new Ok<TResult, IpcError>((TResult)(object)(StatusReplies.TryDequeue(out var status) ? status : Status)),
            _ => new Ok<TResult, IpcError>((TResult)(object)Status)
        };
    }

    private Result<RemoteFoldersView, IpcError> Record(GetRemoteFolders query)
    {
        FolderQueries.Add(query);

        return FoldersReply(query);
    }

    public void OnEvent<TEvent>(Action<TEvent> handler)
        where TEvent : IEvent
        => eventHandlers.Add(handler);

    public void Raise<TEvent>(TEvent @event)
        where TEvent : IEvent
    {
        foreach (var handler in eventHandlers.OfType<Action<TEvent>>()) handler(@event);
    }

    public Task<Result<Unit, IpcError>> SubscribeAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        calls.Add("subscribe");

        return Task.FromResult<Result<Unit, IpcError>>(new Ok<Unit, IpcError>(Unit.Instance));
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}
