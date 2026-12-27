using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;
using AStarDev.CloudSync.Ports;

namespace AStarDev.CloudSync.Persistence;

/// <summary>Registers the SQLite state store.</summary>
public static class PersistenceServiceCollectionExtensions
{
    /// <summary>
    /// Registers <see cref="DatabaseOptions"/>, the EF Core context factory, <see cref="IDatabaseInitialiser"/>, <see cref="IDatabaseState"/>, <see cref="IDatabaseWrites"/>, <see cref="IPlanInputVersion"/>, <see cref="IAccountStore"/>, <see cref="IJobAccounts"/>, <see cref="IRemovedFolderStore"/>,
    /// <see cref="IFolderMoveStore"/>, <see cref="IOperationQueuePruner"/>
    /// the telemetry store on its own <c>telemetry.db</c> (<see cref="TelemetryDatabaseOptions"/>, <see cref="ITelemetryStore"/>, <see cref="ITelemetryWriter"/>, a batching writer and an hourly pruning service), an hourly pruning service for completed operations
    /// and a health check named <c>database</c>. Nothing touches the file until <see cref="IDatabaseInitialiser.InitialiseAsync"/> runs.
    /// </summary>
    /// <param name="services">The collection to add the persistence services to.</param>
    /// <returns>The same collection, for chaining.</returns>
    /// <example>
    /// <code>
    /// builder.Services.AddCloudSyncPersistence();
    /// var result = await provider.GetRequiredService&lt;IDatabaseInitialiser&gt;().InitialiseAsync(cancellationToken);
    /// </code>
    /// </example>
    public static IServiceCollection AddCloudSyncPersistence(this IServiceCollection services)
    {
        AddDatabaseServices(services)
            .AddStateStores()
            .AddTelemetryServices();
        services.AddHealthChecks().AddCheck<DatabaseHealthCheck>(ApplicationConstants.DatabaseHealthCheckName);

        return services;
    }

    private static IServiceCollection AddDatabaseServices(this IServiceCollection services)
    {
        services.AddOptions<DatabaseOptions>().BindConfiguration(DatabaseOptions.ConfigurationSection);
        services.AddSingleton<DatabaseWriteCounter>();
        services.AddSingleton<IDatabaseWrites>(provider => provider.GetRequiredService<DatabaseWriteCounter>());
        services.AddSingleton<IPlanInputVersion>(provider => provider.GetRequiredService<DatabaseWriteCounter>());
        services.AddDbContextFactory<CloudSyncDbContext>((provider, builder) => builder.UseSqlite($"Data Source={provider.GetRequiredService<IOptions<DatabaseOptions>>().Value.Path}").AddInterceptors(provider.GetRequiredService<DatabaseWriteCounter>()));
        services.AddSingleton<DatabaseState>();
        services.AddSingleton<IDatabaseState>(provider => provider.GetRequiredService<DatabaseState>());
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IntegrityCheckRecord>();
        services.AddSingleton<IDatabaseInitialiser, DatabaseInitialiser>();

        return services;
    }

    private static IServiceCollection AddStateStores(this IServiceCollection services)
    {
        services.AddSingleton<IAccountStore, AccountStore>();
        services.AddSingleton<ISyncJobStore, SyncJobStore>();
        services.AddSingleton<IJobAccounts, JobAccounts>();
        services.AddSingleton<ISyncScopeStore, SyncScopeStore>();
        services.AddSingleton<ISyncScopeUpsertStore>(provider => (ISyncScopeUpsertStore)provider.GetRequiredService<ISyncScopeStore>());
        services.AddSingleton<IItemIndexStore, ItemIndexStore>();
        services.AddSingleton<IRemovedFolderStore, RemovedFolderStore>();
        services.AddSingleton<IFolderMoveStore, FolderMoveStore>();
        services.AddSingleton<ILocalObservationStore, LocalObservationStore>();
        services.AddSingleton<OperationStore>();
        services.AddSingleton<IOperationStore>(provider => provider.GetRequiredService<OperationStore>());
        services.AddSingleton<IOperationQueuePruner>(provider => provider.GetRequiredService<OperationStore>());
        services.AddSingleton<IItemStateStore, ItemStateStore>();
        services.AddSingleton<IKnownSnapshotStore, KnownSnapshotStore>();
        services.AddSingleton<IStagedKnownSnapshotStore>(provider => (IStagedKnownSnapshotStore)provider.GetRequiredService<IKnownSnapshotStore>());
        services.AddSingleton<IPlanStore, PlanStore>();
        services.AddSingleton<IConflictStore, ConflictStore>();
        services.AddSingleton<IEventJournal, EventJournalStore>();
        services.AddSingleton<ISettingsStore, SettingsStore>();
        services.AddSingleton<ISyncPauseStore, SettingsStore>();
        services.AddSingleton<IProviderStateStore, ProviderStateStore>();
        services.AddSingleton<ICategoryStore, CategoryStore>();
        services.AddSingleton<ITermStore, TermStore>();
        services.AddSingleton<IFileClassificationStore, FileClassificationStore>();
        services.AddSingleton<IClassificationStateStore, ClassificationStateStore>();
        services.AddSingleton<IFileSearchStore, FileSearchStore>();
        services.AddSingleton<IFileStatisticsStore, FileStatisticsStore>();
        services.AddSingleton<ImageFileStore>();
        services.AddSingleton<IImageFileStore>(provider => provider.GetRequiredService<ImageFileStore>());
        services.AddSingleton<IDuplicateStore, DuplicateStore>();
        services.AddSingleton<IClassifiableFileSource, ClassifiableFileSource>();
        services.AddSingleton<IReclassifyRunStore, ReclassifyRunStore>();

        return services;
    }

    private static IServiceCollection AddTelemetryServices(this IServiceCollection services)
    {
        services.AddOptions<TelemetryDatabaseOptions>().BindConfiguration(TelemetryDatabaseOptions.ConfigurationSection);
        services.AddDbContextFactory<TelemetryDbContext>((provider, builder) => builder.UseSqlite($"Data Source={provider.GetRequiredService<IOptions<TelemetryDatabaseOptions>>().Value.Path}"));
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<ITelemetryStore, TelemetryStore>();
        services.AddSingleton<TelemetryBatchWriter>();
        services.AddSingleton<ITelemetryWriter>(provider => provider.GetRequiredService<TelemetryBatchWriter>());
        services.AddHostedService(provider => provider.GetRequiredService<TelemetryBatchWriter>());
        services.AddHostedService<TelemetryPruningService>();
        services.AddHostedService<OperationPruningService>();
        services.AddHostedService<RemovedItemPruningService>();

        return services;
    }
}
