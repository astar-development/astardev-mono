using AStarDev.FunctionalParadigm;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AStarDev.CloudSync.Persistence;

/// <summary>The EF Core view of the SQLite database. Only Persistence uses it: the UI, providers and Domain never see it.</summary>
internal sealed class CloudSyncDbContext(DbContextOptions<CloudSyncDbContext> options) : DbContext(options)
{
    /// <summary>Set on a context whose transaction stores only bookkeeping the planner never reads, so <see cref="DatabaseWriteCounter"/> does not count it as a change of what is planned from.</summary>
    public bool WritesNoPlanInput { get; set; }

    /// <summary>Connected accounts.</summary>
    public DbSet<AccountEntity> Accounts => Set<AccountEntity>();

    /// <summary>Configured sync relationships.</summary>
    public DbSet<SyncJobEntity> SyncJobs => Set<SyncJobEntity>();

    /// <summary>The remote folders each sync job synchronises.</summary>
    public DbSet<SyncScopeEntity> SyncScopes => Set<SyncScopeEntity>();

    /// <summary>Files and folders under sync, keyed by our identity.</summary>
    public DbSet<ItemEntity> Items => Set<ItemEntity>();

    /// <summary>Items deleted lately, so a client listing what changed learns they are gone.</summary>
    public DbSet<RemovedItemEntity> RemovedItems => Set<RemovedItemEntity>();

    /// <summary>Folders remote deletes removed from the index whose local folders are still to be dealt with.</summary>
    public DbSet<RemovedFolderEntity> RemovedFolders => Set<RemovedFolderEntity>();

    /// <summary>Local folder moves still owed to remote renames.</summary>
    public DbSet<PendingFolderMoveEntity> PendingFolderMoves => Set<PendingFolderMoveEntity>();

    /// <summary>Observations of items over time, local and remote.</summary>
    public DbSet<ItemSnapshotEntity> ItemSnapshots => Set<ItemSnapshotEntity>();

    /// <summary>Per-job provider bookmarks, stored in the <c>ProviderState</c> table.</summary>
    public DbSet<ProviderStateEntity> ProviderStates => Set<ProviderStateEntity>();

    /// <summary>How far the initial crawl of each scope has got.</summary>
    public DbSet<CrawlCheckpointEntity> CrawlCheckpoints => Set<CrawlCheckpointEntity>();

    /// <summary>The delta token of each scope.</summary>
    public DbSet<DeltaStateEntity> DeltaStates => Set<DeltaStateEntity>();

    /// <summary>The durable operation queue.</summary>
    public DbSet<OperationEntity> Operations => Set<OperationEntity>();

    /// <summary>The last reconciled state of each item.</summary>
    public DbSet<KnownSnapshotEntity> KnownSnapshots => Set<KnownSnapshotEntity>();

    /// <summary>Baseline changes waiting for their operation to succeed.</summary>
    public DbSet<StagedKnownEntity> StagedKnownSnapshots => Set<StagedKnownEntity>();

    /// <summary>Disagreements waiting for the user.</summary>
    public DbSet<ConflictEntity> Conflicts => Set<ConflictEntity>();

    /// <summary>The append-only journal of significant occurrences.</summary>
    public DbSet<JournalEntryEntity> EventJournal => Set<JournalEntryEntity>();

    /// <summary>The user settings that were changed from their defaults.</summary>
    public DbSet<SettingEntity> Settings => Set<SettingEntity>();

    /// <summary>Classification categories.</summary>
    public DbSet<CategoryEntity> Categories => Set<CategoryEntity>();

    /// <summary>Classification terms.</summary>
    public DbSet<TermEntity> Terms => Set<TermEntity>();

    /// <summary>Facts classification remembers between runs.</summary>
    public DbSet<ClassificationStateEntity> ClassificationState => Set<ClassificationStateEntity>();

    /// <summary>Links between items and classification terms.</summary>
    public DbSet<FileLinkEntity> FileLinks => Set<FileLinkEntity>();

    /// <summary>The searchable values of every file, written by database triggers.</summary>
    public DbSet<FileSearchEntity> FileSearch => Set<FileSearchEntity>();

    /// <summary>Saves inside a <c>persistence.save</c> span; see <see cref="PersistenceTelemetry"/>.</summary>
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        ChangeTracker.DetectChanges();

        return PersistenceTelemetry.Record(PendingEntries(), () => base.SaveChanges(acceptAllChangesOnSuccess));
    }

    /// <summary>Saves inside a <c>persistence.save</c> span; see <see cref="PersistenceTelemetry"/>.</summary>
    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        ChangeTracker.DetectChanges();

        return PersistenceTelemetry.RecordAsync(PendingEntries(), token => base.SaveChangesAsync(acceptAllChangesOnSuccess, token), cancellationToken);
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder configurationBuilder)
        => configurationBuilder.Properties<DateTimeOffset>().HaveConversion<UtcTicksConverter>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new AccountEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SyncJobEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SyncScopeEntityConfiguration());
        modelBuilder.ApplyConfiguration(new CrawlCheckpointEntityConfiguration());
        modelBuilder.ApplyConfiguration(new DeltaStateEntityConfiguration());
        modelBuilder.ApplyConfiguration(new OperationEntityConfiguration());
        modelBuilder.ApplyConfiguration(new KnownSnapshotEntityConfiguration());
        modelBuilder.ApplyConfiguration(new StagedKnownEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ConflictEntityConfiguration());
        modelBuilder.ApplyConfiguration(new JournalEntryEntityConfiguration());
        modelBuilder.ApplyConfiguration(new SettingEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ItemEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ItemSnapshotEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ProviderStateEntityConfiguration());
        modelBuilder.ApplyConfiguration(new CategoryEntityConfiguration());
        modelBuilder.ApplyConfiguration(new TermEntityConfiguration());
        modelBuilder.ApplyConfiguration(new ClassificationStateEntityConfiguration());
        modelBuilder.ApplyConfiguration(new FileLinkEntityConfiguration());
        modelBuilder.ApplyConfiguration(new FileSearchEntityConfiguration());
        modelBuilder.ApplyConfiguration(new RemovedFolderEntityConfiguration());
        modelBuilder.ApplyConfiguration(new PendingFolderMoveEntityConfiguration());
        modelBuilder.ApplyConfiguration(new RemovedItemEntityConfiguration());
        ConfigureStronglyTypedIds(modelBuilder);
    }

    private static void ConfigureStronglyTypedIds(ModelBuilder modelBuilder)
    {
        foreach (var entityType in modelBuilder.Model.GetEntityTypes().ToList())
        {
            foreach (var property in entityType.ClrType.GetProperties())
            {
                if (StronglyTypedIdConverters.Find(property.PropertyType) is Option<ValueConverter>.Some converter) modelBuilder.Entity(entityType.ClrType).Property(property.Name).HasConversion(converter.Value);
            }
        }
    }

    private int PendingEntries() => ChangeTracker.Entries().Count(entry => entry.State is EntityState.Added or EntityState.Modified or EntityState.Deleted);
}
