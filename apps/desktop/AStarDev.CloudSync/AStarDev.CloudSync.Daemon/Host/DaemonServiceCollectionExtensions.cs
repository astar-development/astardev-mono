using AStarDev.CloudSync.Classification;
using AStarDev.CloudSync.Daemon.Startup;
using AStarDev.CloudSync.IPC;
using AStarDev.CloudSync.Observability;
using AStarDev.CloudSync.OneDrive;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.SingleInstance;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.Daemon;

/// <summary>The daemon's whole service graph in one place, so the host and the tests compose exactly the same services.</summary>
internal static class DaemonServiceCollectionExtensions
{
    /// <summary>
    /// Registers telemetry first, so everything after it is observed, then options, health checks, persistence, classification, the cloud provider, the sync engine, the single-instance guard, the startup stages, the IPC handlers, the IPC route groups and the hosted services. In debug builds the
    /// provider switch comes last, so <c>CloudSync:Provider=Fake</c> can replace the provider. <see cref="StartupHostedService"/> is registered
    /// before <see cref="IpcHostedService"/>, so the IPC server only listens once every startup stage has finished.
    /// </summary>
    /// <example>
    /// <code>
    /// var builder = Host.CreateApplicationBuilder(args);
    /// builder.Services.AddCloudSyncDaemon();
    /// await builder.Build().RunAsync();
    /// </code>
    /// </example>
    public static IServiceCollection AddCloudSyncDaemon(this IServiceCollection services)
        => services
            .AddTelemetryAndOptions()
            .AddPersistenceAndClassification()
            .AddProviderAndSyncEngine()
            .AddStartupAndInfrastructure()
            .AddIpcHandlers()
            .AddIpcRouteGroups()
            .AddHealthChecksAndHostedServices();

    private static IServiceCollection AddTelemetryAndOptions(this IServiceCollection services)
        => services
            .AddCloudSyncTelemetry(ApplicationConstants.ServiceName)
            .AddOptions<IpcOptions>().BindConfiguration(ApplicationConstants.IpcConfigurationSection)
            .Services
            .AddHealthChecks()
            .Services;

    private static IServiceCollection AddPersistenceAndClassification(this IServiceCollection services)
        => services
            .AddCloudSyncPersistence()
            .AddClassification()
            .AddOptions<TelemetrySamplingOptions>().BindConfiguration(ApplicationConstants.TelemetrySamplingConfigurationSection)
            .Services
            .AddSingleton<TelemetrySampler>()
            .AddSingleton<ILoggerProvider, TelemetryLoggerProvider>()
            .AddHostedService<TelemetrySpanListener>()
            .AddSingleton<TelemetryMetricSampler>()
            .AddHostedService(provider => provider.GetRequiredService<TelemetryMetricSampler>());

    private static IServiceCollection AddProviderAndSyncEngine(this IServiceCollection services)
        => services
            .AddOneDriveProvider()
            .AddSingleton<ActivityTracker>()
            .AddSingleton<PublishRequests>()
            .AddSingleton<ICrawlProgressSink, IpcCrawlProgressSink>()
            .AddSingleton<ConflictViewFactory>()
            .AddSingleton<IConflictEventSink, IpcConflictEventSink>()
            .AddSyncEngine()
            .AddSingleton<SyncJobRunners>()
            .AddSingleInstance();

    private static IServiceCollection AddStartupAndInfrastructure(this IServiceCollection services)
        => services
            .AddSingleton(provider => DaemonInstance.OptionsFor(provider.GetRequiredService<IOptions<IpcOptions>>().Value.SocketPath))
            .AddStartupStages()
            .AddHostedService<StartupHostedService>()
            .AddHostedService<ClassificationReclassifyService>()
            .AddSingleton(TimeProvider.System)
            .AddSingleton(provider => UnixSocketIpc.CreateServer(provider.GetRequiredService<IOptions<IpcOptions>>().Value.SocketPath, logger: provider.GetRequiredService<ILoggerFactory>().CreateLogger("AStarDev.CloudSync.IPC")))
            .AddSingleton<AuditJournal>()
            .AddSingleton<AuditQuery>()
            .AddSingleton<ExportQuery>();

    private static IServiceCollection AddIpcHandlers(this IServiceCollection services)
    {
        services.AddSingleton<ConnectAccountHandler>();
        services.AddSingleton<RootSummaryQuery>();
        services.AddSingleton<DriveInfoQuery>();
        services.AddSingleton<RemoteFoldersQuery>();
        services.AddSingleton<DisconnectAccountHandler>();
        services.AddSingleton<AccountsQuery>();
        services.AddSingleton<CreateSyncJobHandler>();
        services.AddSingleton<AddSyncScopeHandler>();
        services.AddSingleton<SetSyncScopeSelectionHandler>();
        services.AddSingleton<AddLocalFolderScopeHandler>();
        services.AddSingleton<RemoveSyncScopeHandler>();
        services.AddSingleton<SyncJobsQuery>();
        services.AddSingleton<SyncScopesQuery>();
        services.AddSingleton<StartSyncHandler>();
        services.AddSingleton<StopSyncHandler>();
        services.AddSingleton<SyncPauseGate>();
        services.AddSingleton<PauseSyncHandler>();
        services.AddSingleton<ResumeSyncHandler>();
        services.AddSingleton<DaemonExit>();
        services.AddSingleton<StopDaemonHandler>();
        services.AddSingleton<ActivitiesQuery>();
        services.AddSingleton<ConflictsQuery>();
        services.AddSingleton<DeadLettersQuery>();
        services.AddSingleton<RetryOperationHandler>();
        services.AddSingleton<IgnoreOperationHandler>();
        services.AddSingleton<ResolveAllDeadLettersHandler>();
        services.AddSingleton<ResolveConflictHandler>();
        services.AddSingleton<SettingsQuery>();
        services.AddSingleton<SetSettingHandler>();
        services.AddSingleton<SetAccountConcurrencyHandler>();
        services.AddSingleton<TransferRate>();
        services.AddSingleton<SyncStatusQuery>();
        services.AddSingleton<DashboardQueueReader>();
        services.AddSingleton<DashboardReader>();
        services.AddSingleton<DashboardSnapshotQuery>();
        services.AddSingleton<OperationLookup>();
        services.AddSingleton<HistoryQuery>();
        services.AddSingleton<QueueQuery>();
        services.AddSingleton<LogsQuery>();
        services.AddSingleton<TracesQuery>();
        services.AddSingleton<DiagnosticsQuery>();
        services.AddSingleton<MetricsQuery>();
        services.AddSingleton<ProvidersQuery>();
        services.AddSingleton<TermsQuery>();
        services.AddSingleton<TermFilesQuery>();
        services.AddSingleton<UserFileTagsQuery>();
        services.AddSingleton<FileSearchQuery>();
        services.AddSingleton<SearchCategoriesQuery>();
        services.AddSingleton<FileStatisticsQuery>();
        services.AddSingleton<ImageFilesQuery>();
        services.AddSingleton<DuplicateGroupsQuery>();
        services.AddSingleton<IFileTrash>(_ => new GioFileTrash(GioFileTrash.Executable));
        services.AddSingleton<RemoveDuplicateCopiesHandler>();
        services.AddSingleton<SuggestionsQuery>();
        services.AddSingleton<ReclassifyTracker>();
        services.AddSingleton<StartReclassifyHandler>();
        services.AddSingleton<ReclassifyStatusQuery>();
        services.AddSingleton<ClassificationCommands>();
        services.AddSingleton<TagFilesByPathHandler>();
        services.AddSingleton<ClassificationTransferHandler>();
        return services;
    }

    private static IServiceCollection AddIpcRouteGroups(this IServiceCollection services)
        => services
            .AddSingleton<IIpcRouteGroup, AccountRoutes>()
            .AddSingleton<IIpcRouteGroup, SyncJobRoutes>()
            .AddSingleton<IIpcRouteGroup, SyncControlRoutes>()
            .AddSingleton<IIpcRouteGroup, SyncStatusRoutes>()
            .AddSingleton<IIpcRouteGroup, SyncRecoveryRoutes>()
            .AddSingleton<IIpcRouteGroup, SettingsRoutes>()
            .AddSingleton<IIpcRouteGroup, AuditRoutes>()
            .AddSingleton<IIpcRouteGroup, ObservabilityRoutes>()
            .AddSingleton<IIpcRouteGroup, SearchRoutes>()
            .AddSingleton<IIpcRouteGroup, StatisticsRoutes>()
            .AddSingleton<IIpcRouteGroup, DuplicateRoutes>()
            .AddSingleton<IIpcRouteGroup, ClassificationTermRoutes>()
            .AddSingleton<IIpcRouteGroup, ClassificationTransferRoutes>()
            .AddSingleton<IIpcRouteGroup, ClassificationReclassifyRoutes>();

    private static IServiceCollection AddHealthChecksAndHostedServices(this IServiceCollection services)
    {
        services.AddHealthChecks().AddCheck<ProviderHealthCheck>(ApplicationConstants.ProviderHealthCheckName);
        services.AddHealthChecks().AddCheck<QueueHealthCheck>(ApplicationConstants.QueueHealthCheckName);
        services.AddHostedService<IpcHostedService>();
        services.AddHostedService<QueuePublisher>();
#if DEBUG
        services.AddDevelopmentProviderSwitch();
#endif

        return services;
    }
}
