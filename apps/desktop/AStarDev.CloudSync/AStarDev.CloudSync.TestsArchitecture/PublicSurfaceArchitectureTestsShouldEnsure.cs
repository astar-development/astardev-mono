using System.Reflection;
using System.Runtime.CompilerServices;
using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;

namespace AStarDev.CloudSync.TestsArchitecture;

public sealed class PublicSurfaceArchitectureTestsShouldEnsure
{
    [Fact]
    public void the_domain_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(ItemId).Assembly,
            "Account", "AccountId", "AccountStatus", "BootstrapMode", "CanonicalItemState", "CanonicalItemStateExtensions", "Category", "CategoryId", "Conflict", "ConflictId", "ConflictStatus", "ConflictType", "ContentFingerprint", "CTag", "DeltaToken", "ETag", "ItemId", "ItemType",
            "KnownSnapshot", "LocalIdentity", "LocalSnapshot", "Operation", "OperationId", "OperationPriority", "OperationStatus", "OperationType", "QuickXorHash",
            "RelativePath", "RemoteItemId", "RemoteSnapshot", "ScopeCoverage", "SnapshotId", "SyncJob", "SyncJobId", "SyncScope", "Term", "TermId", "TermSource",
            "TermStatus");

    [Fact]
    public void the_ports_expose_only_their_approved_public_types()
        => ShouldExposeExactly(typeof(ICloudProvider).Assembly,
            "AccountAlreadyExists", "AccountNotFound", "AuthenticationFailed", "CategoryAlreadyExists", "CategoryNotEmpty", "CategoryNotFound", "ChangeKind", "ClassifiableFile", "ClassificationError", "ConflictNotFound", "CrawlCheckpoint", "DeadLetterCountChanged", "IAccountStore",
            "ICategoryStore", "IClassifiableFileSource", "IClassificationStateStore", "ICloudProvider", "IConflictStore", "IEventJournal", "IFileClassificationStore", "IItemIndexStore", "IItemStateStore", "IJobAccounts", "IKnownSnapshotStore", "IStagedKnownSnapshotStore", "ILocalObservationStore",
            "IOperationQueuePruner", "IReclassifyRunStore", "IRemovedFolderStore", "RemovedFolder", "IFolderMoveStore", "FolderMove", "PendingFolderMoves", "InvalidDeltaToken", "InvalidImportFile", "InvalidSettingValue", "InvalidTermText", "IOperationStore", "IPlanStore", "ISettingsStore",
            "ISyncPauseStore", "IProviderStateStore", "JournalEntry", "JournalPageQuery", "KnownEntry", "ISyncJobStore", "ISyncScopeStore", "ISyncScopeUpsertStore", "ITelemetryStore", "ITelemetryWriter", "ITermStore", "ItemNotFound", "ItemTermLinks", "OperationNotDeadLettered",
            "OperationNotRunning", "Permanent", "ProviderAccount",
            "ProviderChange", "ProviderFeature", "ProviderDeltaPage", "ProviderDriveInfo", "ProviderError", "ProviderItem", "ProviderSnapshotPage", "RateLimited", "ReclassifyRun", "RemoteItemTermLinks", "SettingNames", "StorageFailed", "StoredItem", "StoreError", "SyncJobAlreadyExists",
            "SyncJobNotFound", "UploadRequest",
            "Page`1", "IPlanInputVersion", "OperationCounts", "PlanBatch", "PlannedConflict", "PlannedWork", "SyncScopeAlreadyExists", "SyncScopeNotFound", "TelemetryEntry", "TelemetryKind", "TelemetryQuery", "TermAlreadyExists", "TermFile", "TermFilesPage", "TermNotFound", "IFileSearchStore",
            "FileSearchCriteria", "FileSearchSort", "FoundFile", "FileSearchPage", "IDuplicateStore", "DuplicateCriteria", "DuplicateGroupKey", "DuplicateGroup", "DuplicateCopy", "DuplicateGroupsPage", "Transient", "UnknownSetting",
            "IFileStatisticsStore", "FileStatisticsCriteria", "FileStatistics", "SizeBandCount", "LargeFile", "ExtensionCount", "CategoryCount",
            "IImageFileStore", "ImageFileCriteria", "ImageFileListing", "ImageFileEntry", "ListedImageFile", "UserFileLink", "UserFileLinksPage");

    [Fact]
    public void ipc_exposes_only_its_approved_public_types_and_no_transport()
        => ShouldExposeExactly(typeof(IPC.IIpcServer).Assembly,
            [
             "AccountConnected", "AccountDisconnected", "AccountState", "AccountView", "AccountsView", "ActivitiesView", "ActivityChanged", "ActivityState", "ActivityView", "AddLocalFolderScope", "AddSyncScope", "AssignTerm", "AuditEntryView", "AuditView", "ClassificationCategoryView",
             "ClassificationExportPartView", "ClassificationImportSummaryView", "GetClassificationImportSummary", "ClassificationTransferLimits", "ExportClassification", "ImportClassification", "ClassificationSuggestionView", "ClassificationSuggestionsView", "ClassificationTermSort",
             "ClassificationTermView", "ClassificationTermsView", "CommandOutcome", "CommandResult", "ConflictChoice", "ConflictDetected", "ConflictResolved", "ConflictSideView", "ConflictView", "ConflictsView", "ConnectAccount",
             "ConnectionFailed", "ConnectionLost", "CrawlPhase", "CrawlProgressChanged", "CreateCategory", "CreateSyncJob", "CreateTerm", "DeleteCategory", "DeleteTerm", "DaemonState", "DaemonStatusChanged", "DaemonStatusView", "DashboardChanged", "DashboardOperationView", "DashboardProviderView",
             "DashboardSetup", "DashboardStage", "DashboardView", "DeadLetterResolution", "DeadLetterView", "DeadLettersView", "ResolveAllDeadLetters", "DiagnosticsView", "DisconnectAccount", "DriveInfoView", "ExportAudit", "ExportHistory", "ExportView", "FrameTooLarge",
             "AccountRunningView", "GetAccounts", "GetProviders", "PromoteSuggestion", "ProviderCapability", "ProviderInsightsView", "ProviderView", "ProvidersView", "GetActivities", "GetAudit", "GetClassificationSuggestions", "GetClassificationTerms", "GetReclassifyStatus", "GetTermFiles",
             "GetConflicts", "GetDaemonStatus", "GetDashboardSnapshot", "GetDeadLetters", "GetDiagnostics", "GetDriveInfo", "GetHistory", "GetLogs", "GetQueue", "GetMetrics", "GetRemoteFolders", "GetRemoteRootSummary", "GetSettings", "GetSyncJobs", "GetSyncScopes", "GetSyncStatus", "GetTraces",
             "HandlerFailed", "HealthCheckView", "HistoryEntryView", "HistoryView", "QueueChanged", "QueuedOperationView", "QueueView", "ICommand",
             "IEvent", "IgnoreOperation", "IgnoreSuggestion", "IIpcClient", "IIpcServer", "IpcError", "IQuery`1", "ListenFailed", "LogEntryView", "LogsView", "MalformedFrame", "MetricSampleView", "MetricsView", "NotConnected", "ProviderHealthState", "ReclassifyProgressChanged",
             "ReclassifyStatusView", "RemoteFolderView", "RemoteFoldersView", "RemoteRootSummaryView",
             "RemoveSyncScope", "RenameCategory", "ResolveConflict", "RetryOperation", "SetAccountConcurrency", "SetSetting", "SetSyncScopeSelection", "SettingsView", "SpanView", "StartReclassify", "StartSync", "StartupStep", "StopDaemon", "StopSync", "PauseSync", "SyncPaused", "ResumeSync",
             "SyncResumed", "SyncBootstrapMode", "SyncJobView", "SyncJobsView", "SyncScopeView", "SyncScopesView", "SyncStatusChanged", "UpdateTerm", "SyncStatusView", "TermFileView", "TermFilesView", "SearchFiles", "FileSearchOrder", "FileSearchView", "FileSearchResultView", "GetSearchCategories",
             "SearchCategoriesView", "SearchCategoryView", "SearchTermView",
             "ListImageFiles", "ImageFilePage", "ImageFileView", "VideoExtensions", "FileKind", "ListUserFileTags", "UserFileTagView", "UserFileTagsView",
             "GetFileStatistics", "FileStatisticsView", "NewFilesView", "DailyNewFilesView", "SizeBandView", "LargestFileView", "FileTypeView", "CategoryCountView",
             "GetDuplicateGroups", "GetDuplicateCopies", "DuplicateGroupsView", "DuplicateGroupView", "DuplicateCopiesView", "DuplicateCopyView", "RemoveDuplicateCopies", "DuplicateRemovalGroup", "GetDuplicateRemoval",
             "DuplicateRemovalView", "DuplicateCopyRemovalView", "DuplicateRemovalOutcome", "GetDuplicateRemovalSupport", "DuplicateRemovalSupportView", "DuplicateRemovalSupport",
             "TagFilesByPath", "UntagFilesByPath", "PathTags", "PathTag", "GetFileTagging", "FileTaggingView", "PathTaggingView", "PathTaggingOutcome",
             "TracesView", "UnixSocketIpc"]);

    [Fact]
    public void classification_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Classification.ClassificationServiceCollectionExtensions).Assembly,
            "ClassificationImportSummary", "ClassificationServiceCollectionExtensions", "ClassificationSuggestion", "ExternalTag", "IClassificationReclassifier", "IClassificationStartup", "IClassificationSuggestions", "IClassificationTagger", "IClassificationTermEditor", "IClassificationTransfer",
            "ReclassifyAlreadyRunning", "ReclassifyCompleted", "ReclassifyFailed", "ReclassifyNotNeeded", "ReclassifyOutcome", "ReclassifyProgress", "SuggestionHint");

    [Fact]
    public void the_daemon_exposes_no_public_types()
        => ShouldExposeExactly(typeof(Daemon.IpcOptions).Assembly);

    [Fact]
    public void observability_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Observability.TelemetryServiceCollectionExtensions).Assembly, "CorrelationScope", "TelemetryServiceCollectionExtensions");

    [Fact]
    public void errors_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Errors.ErrorCode).Assembly, "ErrorCode", "ErrorInfo", "ErrorLinks", "IErrorInfo", "InvalidErrorCode");

    [Fact]
    public void the_fake_provider_exposes_no_public_types()
        => ShouldExposeExactly(typeof(FakeProvider.FakeCloudProvider).Assembly);

    [Fact]
    public void persistence_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Persistence.DatabaseOptions).Assembly,
            "DatabaseError", "DatabaseMode", "DatabaseOptions", "DatabaseUnavailable", "IDatabaseInitialiser", "IDatabaseState", "IDatabaseWrites",
            "MigrationFailed", "PersistenceServiceCollectionExtensions", "TelemetryDatabaseOptions");

    [Fact]
    public void onedrive_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(OneDrive.OneDriveServiceCollectionExtensions).Assembly, "OneDriveServiceCollectionExtensions");

    [Fact]
    public void the_sync_engine_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(SyncEngine.SyncRunner).Assembly,
            "CanonicalStateReader", "ConflictItemBusy", "ConflictItemGone", "ConflictNotOpen", "ConflictResolution", "ConflictResolver", "IConflictEventSink", "ICrawlProgressSink", "CrawlProgress", "DeltaPollingOptions", "IOperationExecutor", "KeepBothCopyFailed", "LocalContentHash",
            "LocalObservationOptions", "LocalObservationRunner", "OperationScheduler", "OperationSchedulerOptions", "PlanSummary", "ResolutionError", "ResolutionStoreFailed", "SyncEngineServiceCollectionExtensions", "SyncPlanner", "SyncRunner");

    [Fact]
    public void single_instance_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(SingleInstance.ISingleInstanceGuard).Assembly,
            "ActivationRequestedEventArgs", "HandedOff", "InstanceClaim", "ISingleInstanceGuard", "LockUnavailable", "NotAnswered", "Primary", "PrimaryInstance", "SingleInstanceOptions", "SingleInstanceOptionsFactory", "SingleInstanceServiceCollectionExtensions");

    [Fact]
    public void desktop_notifications_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Desktop.Notifications.NotifySend).Assembly,
            "DesktopNotification", "NotificationUrgency", "NotifySend", "NotifySendError", "NotifySendFailed", "NotifySendUnavailable");

    [Fact]
    public void desktop_theming_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Desktop.Theming.ThemeSwitcher).Assembly,
            "ThemeCatalogue", "ThemeChoice", "ThemeSwitchError", "ThemeSwitchNoApplication", "ThemeSwitchUnknownTheme", "ThemeSwitcher");

    [Fact]
    public void the_functional_paradigm_library_exposes_only_its_approved_public_types()
        => ShouldExposeExactly(typeof(Try).Assembly,
            "ErrorResponse", "Exceptional", "Exceptional`1", "ExceptionalExtensions", "Fail`2", "Failure`1", "FoldExtensions", "Invalid`1",
            "LinqExtensions", "MapErrorExtensions", "Ok`2", "Option", "Option`1", "OptionExtensions", "OptionLinqExtensions", "OptionReferenceExtensions",
            "PipeExtensions", "Result", "Result`2", "ResultExtensions", "RetryExtensions", "Success`1", "Try", "Unit", "Valid`1", "Validation", "Validation`1",
            "ValidationError", "ValidationErrorFactory", "ValidationExtensions");

    private static void ShouldExposeExactly(Assembly assembly, params string[] approvedTypeNames)
        => assembly.GetExportedTypes()
            .Where(type => type.DeclaringType is null && !type.IsDefined(typeof(CompilerGeneratedAttribute)))
            .Select(type => type.Name)
            .Order()
            .ShouldBe(approvedTypeNames.Order());
}
