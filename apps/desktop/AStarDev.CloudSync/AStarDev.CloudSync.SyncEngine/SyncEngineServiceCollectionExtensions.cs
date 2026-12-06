using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.SyncEngine;

/// <summary>Registers the sync engine.</summary>
public static class SyncEngineServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="SyncRunner"/>, <see cref="SyncPlanner"/>, <see cref="ConflictResolver"/>, <see cref="CanonicalStateReader"/> and <see cref="OperationScheduler"/>, whose executor performs downloads, uploads, renames and deletes and commits baselines only on success. A host that
    /// registers its own <see cref="IOperationExecutor"/> or <see cref="IConflictEventSink"/> before calling this replaces the built-in one; without a sink, conflict announcements go nowhere. It needs <see cref="ICloudProvider"/>, <see cref="IItemIndexStore"/>, <see cref="ISyncScopeStore"/>,
    /// <see cref="ISyncJobStore"/>, <see cref="IJobAccounts"/>, <see cref="IEventJournal"/>, <see cref="IPlanStore"/>, <see cref="IPlanInputVersion"/>, <see cref="IRemovedFolderStore"/>, <see cref="IFolderMoveStore"/>, <see cref="ISettingsStore"/>, <see cref="ICrawlProgressSink"/> and
    /// <see cref="TimeProvider"/>
    /// to be registered by the host; nothing runs until <see cref="SyncRunner.StartAsync"/> is called.
    /// </summary>
    /// <param name="services">The collection to add the engine to.</param>
    /// <returns>The same collection, for chaining.</returns>
    /// <example>
    /// <code>
    /// builder.Services.AddSyncEngine();
    /// await provider.GetRequiredService&lt;SyncRunner&gt;().StartAsync(jobId, cancellationToken);
    /// </code>
    /// </example>
    public static IServiceCollection AddSyncEngine(this IServiceCollection services)
    {
        services.AddSingleton(provider => new CrawlContext(
            provider.GetRequiredService<ICloudProvider>(),
            provider.GetRequiredService<IJobAccounts>(),
            provider.GetRequiredService<IItemIndexStore>(),
            provider.GetRequiredService<ISyncScopeStore>(),
            provider.GetRequiredService<ICrawlProgressSink>()));
        services.AddSingleton(provider => new InitialCrawler(provider.GetRequiredService<CrawlContext>(), provider.GetRequiredService<TimeProvider>(), provider.GetRequiredService<ILogger<InitialCrawler>>()));
        services.AddSingleton(provider => new DeltaProcessingService(
            provider.GetRequiredService<CrawlContext>(),
            provider.GetRequiredService<InitialCrawler>(),
            provider.GetRequiredService<JobDiskGate>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<DeltaProcessingService>>()));
        services.AddSingleton<JobDiskGate>();
        services.AddSingleton(provider => new RenamedFolderMover(
            provider.GetRequiredService<ISyncJobStore>(),
            provider.GetRequiredService<IFolderMoveStore>(),
            provider.GetRequiredService<ILocalFileStore>(),
            provider.GetRequiredService<JobDiskGate>(),
            provider.GetRequiredService<ILogger<RenamedFolderMover>>()));
        services.AddOptions<DeltaPollingOptions>().BindConfiguration(DeltaPollingOptions.ConfigurationSection);
        services.AddSingleton(provider => new SyncRunner(
            provider.GetRequiredService<ISyncJobStore>(),
            provider.GetRequiredService<InitialCrawler>(),
            provider.GetRequiredService<DeltaProcessingService>(),
            provider.GetRequiredService<SyncPlanner>(),
            provider.GetRequiredService<RenamedFolderMover>(),
            provider.GetRequiredService<RemovedFolderCleanup>(),
            provider.GetRequiredService<IPlanInputVersion>(),
            provider.GetRequiredService<IOptions<DeltaPollingOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<SyncRunner>>()));
        services.AddOptions<LocalObservationOptions>().BindConfiguration(LocalObservationOptions.ConfigurationSection);
        services.TryAddSingleton<ILocalIdentityReader, UnixLocalIdentityReader>();
        services.TryAddSingleton<ILocalFileSystem, PhysicalLocalFileSystem>();
        services.AddSingleton(provider => new LocalObserver(
            provider.GetRequiredService<ILocalFileSystem>(),
            provider.GetRequiredService<ILocalObservationStore>(),
            provider.GetRequiredService<ISyncScopeStore>(),
            provider.GetRequiredService<IFolderMoveStore>(),
            provider.GetRequiredService<JobDiskGate>(),
            provider.GetRequiredService<IOptions<LocalObservationOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<LocalObserver>>()));
        services.AddSingleton(provider => new LocalObservationRunner(provider.GetRequiredService<ISyncJobStore>(), provider.GetRequiredService<LocalObserver>(), provider.GetRequiredService<ILogger<LocalObservationRunner>>()));
        services.AddSingleton(provider => new RemovedFolderCleanup(
            provider.GetRequiredService<ISyncJobStore>(),
            provider.GetRequiredService<ISyncScopeStore>(),
            provider.GetRequiredService<IRemovedFolderStore>(),
            provider.GetRequiredService<ILocalFileStore>(),
            provider.GetRequiredService<ILogger<RemovedFolderCleanup>>()));
        services.AddOptions<OperationSchedulerOptions>().BindConfiguration(OperationSchedulerOptions.ConfigurationSection);
        services.TryAddSingleton<ILocalFileStore, PhysicalLocalFileStore>();
        services.TryAddSingleton<IOperationExecutor>(provider => new OperationExecutor(
            provider.GetRequiredService<ISyncJobStore>(),
            provider.GetRequiredService<IJobAccounts>(),
            provider.GetRequiredService<IItemStateStore>(),
            provider.GetRequiredService<IKnownSnapshotStore>(),
            provider.GetRequiredService<ICloudProvider>(),
            provider.GetRequiredService<ILocalFileStore>(),
            provider.GetRequiredService<LocalObserver>()));
        services.AddSingleton(provider => new OperationScheduler(
            provider.GetRequiredService<IOperationStore>(),
            provider.GetRequiredService<ISettingsStore>(),
            new KnownSnapshotCommitter(provider.GetRequiredService<IOperationExecutor>(), provider.GetRequiredService<IKnownSnapshotStore>(), provider.GetRequiredService<IStagedKnownSnapshotStore>(), provider.GetRequiredService<ISyncScopeStore>(), provider.GetRequiredService<IItemStateStore>()),
            provider.GetRequiredService<IOptions<OperationSchedulerOptions>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<OperationScheduler>>()));
        services.TryAddSingleton<IConflictEventSink, NullConflictEventSink>();
        services.AddSingleton(provider => new SyncPlanner(
            new PlanInputStores(
                provider.GetRequiredService<ISyncJobStore>(),
                provider.GetRequiredService<ISyncScopeStore>(),
                provider.GetRequiredService<IItemStateStore>(),
                provider.GetRequiredService<IKnownSnapshotStore>(),
                provider.GetRequiredService<IOperationStore>()),
            new PlanOutputs(provider.GetRequiredService<IPlanStore>(), provider.GetRequiredService<IConflictStore>(), provider.GetRequiredService<IConflictEventSink>()),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<SyncPlanner>>(),
            SyncPlannerOptions.Default));
        services.AddSingleton(provider => new CanonicalStateReader(provider.GetRequiredService<IItemStateStore>(), provider.GetRequiredService<IKnownSnapshotStore>()));
        services.AddSingleton(provider => new ConflictResolver(
            new ConflictStores(
                provider.GetRequiredService<IConflictStore>(),
                provider.GetRequiredService<ISyncJobStore>(),
                provider.GetRequiredService<IItemStateStore>(),
                provider.GetRequiredService<IKnownSnapshotStore>(),
                provider.GetRequiredService<IOperationStore>()),
            new KeepBothCopyWriter(provider.GetRequiredService<ILocalFileStore>(), provider.GetRequiredService<ILocalObservationStore>(), provider.GetRequiredService<TimeProvider>()),
            new ResolutionRecorder(provider.GetRequiredService<IEventJournal>(), provider.GetRequiredService<IConflictEventSink>(), provider.GetRequiredService<TimeProvider>()),
            provider.GetRequiredService<SyncPlanner>(),
            provider.GetRequiredService<ILogger<ConflictResolver>>()));

        return services;
    }
}
