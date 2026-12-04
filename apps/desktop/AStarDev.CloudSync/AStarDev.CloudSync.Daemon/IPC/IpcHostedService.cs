using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using Microsoft.Extensions.Hosting;

namespace AStarDev.CloudSync.Daemon;

/// <summary>Serves the IPC contract. Registered after <see cref="StartupHostedService"/>: <see cref="StatusChannelStage"/> already listens, answering only <see cref="GetDaemonStatus"/>; every other handler is mapped here, once every recovery stage has finished.</summary>
internal sealed class IpcHostedService(IIpcServer server, ConnectAccountHandler connectAccount, DisconnectAccountHandler disconnectAccount, AccountsQuery accounts, RootSummaryQuery rootSummary, DriveInfoQuery driveInfo, RemoteFoldersQuery remoteFolders, CreateSyncJobHandler createSyncJob, AddSyncScopeHandler addSyncScope, SetSyncScopeSelectionHandler setSyncScopeSelection, AddLocalFolderScopeHandler addLocalFolderScope, RemoveSyncScopeHandler removeSyncScope, SyncJobsQuery syncJobs, SyncScopesQuery syncScopes, StartSyncHandler startSync, StopSyncHandler stopSync, PauseSyncHandler pauseSync, ResumeSyncHandler resumeSync, StopDaemonHandler stopDaemon, ActivitiesQuery activities, ConflictsQuery conflicts, DeadLettersQuery deadLetters, RetryOperationHandler retryOperation, IgnoreOperationHandler ignoreOperation, ResolveAllDeadLettersHandler resolveAllDeadLetters, ResolveConflictHandler resolveConflict, SettingsQuery settings, SetSettingHandler setSetting, SetAccountConcurrencyHandler setAccountConcurrency, SyncStatusQuery syncStatus, DashboardSnapshotQuery dashboard, HistoryQuery history, QueueQuery queue, LogsQuery logs, TracesQuery traces, DiagnosticsQuery diagnostics, MetricsQuery metrics, ProvidersQuery providers, AuditQuery audit, ExportQuery export, TermsQuery terms, TermFilesQuery termFiles, FileSearchQuery fileSearch, SearchCategoriesQuery searchCategories, SuggestionsQuery suggestions, StartReclassifyHandler startReclassify, ReclassifyStatusQuery reclassifyStatus, ClassificationCommands classification, ClassificationTransferHandler transfer, StartupProgress progress) : IHostedService
{
    /// <inheritdoc/>
    /// <remarks>Maps every request handler, then reports the daemon <see cref="DaemonState.Running"/> to subscribed UIs.</remarks>
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        await progress.ReportAsync(StartupStep.AcceptingConnections, cancellationToken);
        server.MapCommand<ConnectAccount>(connectAccount.HandleAsync);
        server.MapCommand<DisconnectAccount>(disconnectAccount.HandleAsync);
        server.MapQuery<GetAccounts, AccountsView>(accounts.HandleAsync);
        server.MapQuery<GetRemoteRootSummary, RemoteRootSummaryView>(rootSummary.HandleAsync);
        server.MapQuery<GetDriveInfo, DriveInfoView>(driveInfo.HandleAsync);
        server.MapQuery<GetRemoteFolders, RemoteFoldersView>(remoteFolders.HandleAsync);
        server.MapCommand<CreateSyncJob>(createSyncJob.HandleAsync);
        server.MapCommand<AddSyncScope>(addSyncScope.HandleAsync);
        server.MapCommand<SetSyncScopeSelection>(setSyncScopeSelection.HandleAsync);
        server.MapCommand<AddLocalFolderScope>(addLocalFolderScope.HandleAsync);
        server.MapCommand<RemoveSyncScope>(removeSyncScope.HandleAsync);
        server.MapQuery<GetSyncJobs, SyncJobsView>(syncJobs.HandleAsync);
        server.MapQuery<GetSyncScopes, SyncScopesView>(syncScopes.HandleAsync);
        server.MapCommand<StartSync>(startSync.HandleAsync);
        server.MapCommand<StopSync>(stopSync.HandleAsync);
        server.MapCommand<PauseSync>(pauseSync.HandleAsync);
        server.MapCommand<ResumeSync>(resumeSync.HandleAsync);
        server.MapCommand<StopDaemon>(stopDaemon.HandleAsync);
        server.MapQuery<GetActivities, ActivitiesView>(activities.HandleAsync);
        server.MapQuery<GetConflicts, ConflictsView>(conflicts.HandleAsync);
        server.MapQuery<GetDeadLetters, DeadLettersView>(deadLetters.HandleAsync);
        server.MapCommand<RetryOperation>(retryOperation.HandleAsync);
        server.MapCommand<IgnoreOperation>(ignoreOperation.HandleAsync);
        server.MapCommand<ResolveAllDeadLetters>(resolveAllDeadLetters.HandleAsync);
        server.MapCommand<ResolveConflict>(resolveConflict.HandleAsync);
        server.MapQuery<GetSettings, SettingsView>(settings.HandleAsync);
        server.MapCommand<SetSetting>(setSetting.HandleAsync);
        server.MapCommand<SetAccountConcurrency>(setAccountConcurrency.HandleAsync);
        server.MapQuery<GetSyncStatus, SyncStatusView>(syncStatus.HandleAsync);
        server.MapQuery<GetDashboardSnapshot, DashboardView>(dashboard.HandleAsync);
        server.MapQuery<GetHistory, HistoryView>(history.HandleAsync);
        server.MapQuery<GetQueue, QueueView>(queue.HandleAsync);
        server.MapQuery<GetLogs, LogsView>(logs.HandleAsync);
        server.MapQuery<GetTraces, TracesView>(traces.HandleAsync);
        server.MapQuery<GetDiagnostics, DiagnosticsView>(diagnostics.HandleAsync);
        server.MapQuery<GetMetrics, MetricsView>(metrics.HandleAsync);
        server.MapQuery<GetProviders, ProvidersView>(providers.HandleAsync);
        server.MapQuery<GetAudit, AuditView>(audit.HandleAsync);
        server.MapQuery<ExportHistory, ExportView>(export.HandleAsync);
        server.MapQuery<ExportAudit, ExportView>(export.HandleAsync);
        server.MapQuery<GetClassificationTerms, ClassificationTermsView>(terms.HandleAsync);
        server.MapQuery<GetTermFiles, TermFilesView>(termFiles.HandleAsync);
        server.MapQuery<SearchFiles, FileSearchView>(fileSearch.HandleAsync);
        server.MapQuery<GetSearchCategories, SearchCategoriesView>(searchCategories.HandleAsync);
        server.MapQuery<GetClassificationSuggestions, ClassificationSuggestionsView>(suggestions.HandleAsync);
        server.MapQuery<ExportClassification, ClassificationExportPartView>(transfer.ExportAsync);
        server.MapCommand<ImportClassification>(transfer.ImportAsync);
        server.MapQuery<GetClassificationImportSummary, ClassificationImportSummaryView>((query, _) => Task.FromResult(transfer.Summary(query)));
        server.MapCommand<StartReclassify>(startReclassify.HandleAsync);
        server.MapQuery<GetReclassifyStatus, ReclassifyStatusView>(reclassifyStatus.HandleAsync);
        server.MapCommand<AssignTerm>(classification.AssignAsync);
        server.MapCommand<PromoteSuggestion>(classification.PromoteAsync);
        server.MapCommand<IgnoreSuggestion>(classification.IgnoreAsync);
        server.MapCommand<CreateCategory>(classification.CreateCategoryAsync);
        server.MapCommand<RenameCategory>(classification.RenameCategoryAsync);
        server.MapCommand<DeleteCategory>(classification.DeleteCategoryAsync);
        server.MapCommand<CreateTerm>(classification.CreateTermAsync);
        server.MapCommand<UpdateTerm>(classification.UpdateTermAsync);
        server.MapCommand<DeleteTerm>(classification.DeleteTermAsync);
        await progress.ReadyAsync(cancellationToken);
    }

    public async Task StopAsync(CancellationToken cancellationToken) => _ = await server.StopAsync(cancellationToken);
}
