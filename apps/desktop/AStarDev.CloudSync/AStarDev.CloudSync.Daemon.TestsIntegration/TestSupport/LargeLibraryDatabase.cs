using System.Reflection;
using AStarDev.CloudSync.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.Daemon.TestsIntegration;

/// <summary>What a cached large library is built from; any change gives a different file, so a stale one is never reused.</summary>
/// <param name="CacheDirectory">Where built libraries are kept between test runs.</param>
/// <param name="MigrationId">The latest migration of the schema the library was built with.</param>
/// <param name="SeederVersion">The version of the seeder that filled it.</param>
/// <param name="ImageCount">How many image files it holds.</param>
internal sealed record LargeLibraryKey(string CacheDirectory, string MigrationId, int SeederVersion, int ImageCount)
{
    /// <summary>The cached file's path.</summary>
    public string FilePath => Path.Combine(CacheDirectory, $"cloudsync-{MigrationId}-seeder{SeederVersion}-{ImageCount}.db");
}

/// <summary>
/// A migrated cloudsync.db holding many image files, built once into a temp cache and copied for each test, for volume tests only.
/// Two accounts with one job each; every tenth file is only at the provider; every fifth is linked to one of ten terms.
/// </summary>
internal static class LargeLibraryDatabase
{
    /// <summary>Raise this whenever the seeded content changes, so cached libraries are rebuilt.</summary>
    public const int SeederVersion = 1;

    /// <summary>The local root of every seeded job.</summary>
    public const string LocalRoot = "/home/ada/OneDrive";

    /// <summary>The newest migration of the CloudSync database.</summary>
    public static string LatestMigrationId { get; } = typeof(DatabaseOptions).Assembly.GetTypes()
        .Where(type => type.GetCustomAttribute<DbContextAttribute>()?.ContextType.Name == "CloudSyncDbContext")
        .Select(type => type.GetCustomAttribute<MigrationAttribute>()?.Id)
        .OfType<string>()
        .Max(StringComparer.Ordinal)!;

    /// <summary>The environment variable naming the cache folder; unset or empty uses <c>astardev-test-dbs</c> in the temp folder, which may be RAM-backed.</summary>
    public const string CacheVariable = "ASTARDEV_TEST_DB_CACHE";

    /// <summary>The key of a library of <paramref name="imageCount"/> images for the current schema and seeder, in the cache folder.</summary>
    public static LargeLibraryKey Key(int imageCount) => Key(imageCount, Environment.GetEnvironmentVariable);

    /// <summary>The key of a library of <paramref name="imageCount"/> images, reading the cache folder through <paramref name="environment"/>.</summary>
    public static LargeLibraryKey Key(int imageCount, Func<string, string?> environment)
    {
        var folder = environment(CacheVariable);

        return new(string.IsNullOrEmpty(folder) ? Path.Combine(Path.GetTempPath(), "astardev-test-dbs") : folder, LatestMigrationId, SeederVersion, imageCount);
    }

    /// <summary>Copies the library to <paramref name="targetPath"/>, building it first when it is not cached. Disposing the copy deletes it and its journal files.</summary>
    public static async Task<LargeLibraryCopy> CopyAsync(LargeLibraryKey key, string targetPath, CancellationToken cancellationToken)
    {
        var cached = await GetOrBuildAsync(key, cancellationToken);
        Directory.CreateDirectory(Path.GetDirectoryName(targetPath)!);
        File.Copy(cached, targetPath);

        return new LargeLibraryCopy(targetPath);
    }

    /// <summary>The cached library's path, building it when missing. Concurrent builders each build under their own name and the first to finish wins, so no test reads a half-built file.</summary>
    public static async Task<string> GetOrBuildAsync(LargeLibraryKey key, CancellationToken cancellationToken)
    {
        if (File.Exists(key.FilePath)) return key.FilePath;

        var work = Path.Combine(key.CacheDirectory, $"building-{Guid.NewGuid():N}");
        try
        {
            var built = Path.Combine(work, "cloudsync.db");
            await MigrateAsync(work, built, cancellationToken);
            await SeedAsync(built, key.ImageCount, cancellationToken);
            try
            {
                File.Move(built, key.FilePath);
            }
            catch (IOException) when (File.Exists(key.FilePath))
            {
                // Another builder finished first; its file is identical.
            }

            DeleteReplaced(key);
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, recursive: true);
        }

        return key.FilePath;
    }

    // A library of the same size built for an older schema or seeder is never read again, so it only takes space.
    private static void DeleteReplaced(LargeLibraryKey key)
    {
        foreach (var file in Directory.EnumerateFiles(key.CacheDirectory, $"cloudsync-*-seeder*-{key.ImageCount}.db").Where(file => file != key.FilePath))
        {
            try
            {
                File.Delete(file);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Another process holds it; a later build deletes it.
            }
        }
    }

    private static async Task MigrateAsync(string work, string databasePath, CancellationToken cancellationToken)
    {
        var builder = Microsoft.Extensions.Hosting.Host.CreateApplicationBuilder();
        builder.Logging.ClearProviders();
        builder.Configuration[$"{DatabaseOptions.ConfigurationSection}:{nameof(DatabaseOptions.Path)}"] = databasePath;
        builder.Configuration[$"{TelemetryDatabaseOptions.ConfigurationSection}:{nameof(TelemetryDatabaseOptions.Path)}"] = Path.Combine(work, "telemetry.db");
        builder.Services.AddCloudSyncPersistence();
        using var host = builder.Build();
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(cancellationToken);
    }

    private static async Task SeedAsync(string databasePath, int imageCount, CancellationToken cancellationToken)
    {
        SqliteConnection.ClearAllPools();
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(cancellationToken);
        await using (var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken))
        {
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = SeedSql;
            command.Parameters.AddWithValue("$count", imageCount);
            command.Parameters.AddWithValue("$root", LocalRoot);
            command.Parameters.AddWithValue("$ticks", new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero).UtcTicks);
            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }

        // Folds the write-ahead log into the file, so the one file is the whole database.
        await using var checkpoint = connection.CreateCommand();
        checkpoint.CommandText = "PRAGMA journal_mode = DELETE";
        await checkpoint.ExecuteNonQueryAsync(cancellationToken);
    }

    private const string GuidText = "substr(h, 1, 8) || '-' || substr(h, 9, 4) || '-' || substr(h, 13, 4) || '-' || substr(h, 17, 4) || '-' || substr(h, 21, 12)";

    private const string SeedSql = $"""
        CREATE TEMP TABLE Seed AS
            WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < $count)
            SELECT i, {GuidText} AS Id FROM (SELECT i, hex(randomblob(16)) AS h FROM n);
        CREATE TEMP TABLE SeedJob AS
            SELECT j AS Number, 'A0000000-0000-0000-0000-00000000000' || j AS AccountId, 'B0000000-0000-0000-0000-00000000000' || j AS JobId FROM (SELECT 0 AS j UNION ALL SELECT 1);
        INSERT INTO Accounts (Id, AccountIdentifier, CreatedUtc, DisplayName, MaxConcurrentOperations, ProviderType, Status)
            SELECT AccountId, 'library-' || Number, $ticks, 'library-' || Number || '@example.com', 4, 'OneDrive', 'Connected' FROM SeedJob;
        INSERT INTO SyncJobs (Id, AccountId, BootstrapMode, CreatedUtc, Enabled, LocalRootPath, Name, RemoteRootId, UpdatedUtc)
            SELECT JobId, AccountId, 'Merge', $ticks, 1, $root || Number, 'OneDrive', 'root', $ticks FROM SeedJob;
        INSERT INTO Categories (Id, Name) VALUES ('C0000000-0000-0000-0000-000000000001', 'Place');
        WITH RECURSIVE t(k) AS (SELECT 0 UNION ALL SELECT k + 1 FROM t WHERE k < 9)
        INSERT INTO Terms (Id, CategoryId, Source, Status, Text)
            SELECT printf('70000000-0000-0000-0000-%012d', k), 'C0000000-0000-0000-0000-000000000001', 'Seed', 'Active', 'term-' || k FROM t;
        INSERT INTO Items (Id, SyncJobId, ItemType, RemoteItemId, LocalPath, IsOnDisk, CreatedUtc, UpdatedUtc)
            SELECT s.Id, j.JobId, 'File', 'remote-' || s.i, 'Pictures/' || (s.i % 500) || '/IMG_' || s.i || CASE s.i % 3 WHEN 0 THEN '.jpg' WHEN 1 THEN '.png' ELSE '.heic' END,
                   s.i % 10 <> 0, $ticks + s.i, $ticks + s.i
            FROM Seed AS s JOIN SeedJob AS j ON j.Number = s.i % 2;
        INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, Hash, ObservedUtc, SnapshotSource)
            SELECT upper(hex(randomblob(4)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(2)) || '-' || hex(randomblob(6))), Id, 1000000 + i, $ticks,
                   CASE WHEN i % 10 <> 0 THEN substr(hex(randomblob(20)), 1, 27) || '=' END, $ticks, CASE WHEN i % 10 <> 0 THEN 'Local' ELSE 'Remote' END
            FROM Seed;
        INSERT INTO FileLinks (ItemId, TermId, Origin)
            SELECT Id, printf('70000000-0000-0000-0000-%012d', (i / 5) % 10), 'Auto' FROM Seed WHERE i % 5 = 0;
        """;
}

/// <summary>One test's own copy of a large library. Disposing it deletes the file and its journal files, so a 600 MB copy never outlives its test.</summary>
/// <param name="Path">Where the copy is.</param>
internal sealed record LargeLibraryCopy(string Path) : IAsyncDisposable
{
    /// <inheritdoc/>
    public ValueTask DisposeAsync()
    {
        SqliteConnection.ClearAllPools();
        foreach (var file in new[] { Path, $"{Path}-wal", $"{Path}-shm", $"{Path}-journal" }) File.Delete(file);

        return ValueTask.CompletedTask;
    }
}
