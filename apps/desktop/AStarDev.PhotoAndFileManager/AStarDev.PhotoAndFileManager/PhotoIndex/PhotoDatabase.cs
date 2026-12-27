using System.Runtime.CompilerServices;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.PhotoAndFileManager.PhotoIndex;

/// <summary>Opens and migrates the photo and file manager's own SQLite database file.</summary>
/// <param name="path">The database file; its folder is created when it is migrated.</param>
internal sealed class PhotoDatabase(string path, ILoggerFactory? loggerFactory = null)
{
    private const string ApplicationName = "astardev-photomanager";

    private const string FileName = "photos.db";

    private const int BusyTimeoutSeconds = 60;

    private const int BusySnapshotErrorCode = 517;

    private static readonly TimeSpan MigrationRetryDelay = TimeSpan.FromMilliseconds(250);

    private readonly SemaphoreSlim migrationGate = new(1, 1);

    private readonly PhotoDatabaseTransactionDiagnostics transactionDiagnostics = new((loggerFactory ?? NullLoggerFactory.Instance).CreateLogger<PhotoDatabaseTransactionDiagnostics>());

    private volatile bool migrated;

    /// <summary>The database file.</summary>
    public string Path { get; } = path;

    /// <summary>Builds <c>&lt;data home&gt;/astardev-photomanager/photos.db</c>; nothing is created on disk.</summary>
    /// <param name="xdgDataHome">The <c>XDG_DATA_HOME</c> value. Null, empty or white space means unset.</param>
    /// <param name="homeDirectory">The user's home folder, used with <c>.local/share</c> when <paramref name="xdgDataHome"/> is unset.</param>
    public static string DefaultPath(string? xdgDataHome, string homeDirectory)
        => System.IO.Path.Combine(string.IsNullOrWhiteSpace(xdgDataHome) ? System.IO.Path.Combine(homeDirectory, ".local", "share") : xdgDataHome, ApplicationName, FileName);

    /// <summary>A new context on the database file. The caller disposes it.</summary>
    /// <param name="callerMemberName">The operation opening the context.</param>
    /// <param name="sourceFilePath">The source file opening the context; only its base name is logged.</param>
    public PhotoIndexDbContext CreateContext([CallerMemberName] string callerMemberName = "", [CallerFilePath] string sourceFilePath = "")
        => CreateContext(OperationName(callerMemberName, sourceFilePath));

    /// <summary>A new context tagged with the supplied operation. The caller disposes it.</summary>
    /// <param name="operationName">A safe, non-sensitive operation label.</param>
    public PhotoIndexDbContext CreateContext(string operationName)
    {
        var connection = new SqliteConnectionStringBuilder { DataSource = Path, DefaultTimeout = BusyTimeoutSeconds };
        var context = new PhotoIndexDbContext(new DbContextOptionsBuilder<PhotoIndexDbContext>()
            .UseSqlite(connection.ToString())
            .AddInterceptors(transactionDiagnostics.TransactionInterceptor, transactionDiagnostics.CommandInterceptor)
            .Options)
        {
            OperationName = operationName
        };

        return context;
    }

    /// <summary>Creates the folder and database when missing, applies pending migrations once and switches the file to write-ahead logging.</summary>
    /// <returns><see cref="Unit"/>; or the reason the database cannot be created or migrated.</returns>
    public Task<Result<Unit, string>> MigrateAsync(CancellationToken cancellationToken)
        => Try.RunAsync(async token =>
        {
            if (migrated) return Unit.Instance;

            await migrationGate.WaitAsync(token);
            try
            {
                if (migrated) return Unit.Instance;

                _ = Directory.CreateDirectory(System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(Path))!);
                // SQLite blocks the thread it runs on, a migration of a large index takes seconds, and the first to ask can be the UI thread.
                await Task.Run(async () =>
                {
                    await using var migrating = await HoldMigrationFileAsync(token);
                    await using var context = CreateContext();
                    await ReleaseAbandonedLockAsync(context, token);
                    await context.Database.MigrateAsync(token);
                    _ = await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL", token);
                }, token);
                migrated = true;

                return Unit.Instance;
            }
            finally
            {
                _ = migrationGate.Release();
            }
        }, cancellationToken).ToResultAsync(exception => exception.Message);

    /// <summary>Begins a deferred SQLite transaction; reads do not hold the writer lock until the first write.</summary>
    /// <param name="context">The context that will use the transaction.</param>
    /// <param name="cancellationToken">Stops opening the connection.</param>
    /// <returns>The transaction; dispose it after the context has finished using it.</returns>
    public async Task<SqliteTransaction> BeginDeferredTransactionAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        await context.Database.OpenConnectionAsync(cancellationToken);

        var transaction = ((SqliteConnection)context.Database.GetDbConnection()).BeginTransaction(deferred: true);
        context.UsesDeferredTransaction = true;

        return transaction;
    }

    /// <summary>Whether a deferred read transaction became stale before it could acquire the writer lock.</summary>
    public static bool IsBusySnapshot(SqliteException exception) => exception.SqliteExtendedErrorCode == BusySnapshotErrorCode;

    /// <summary>Migrates the database on first use, then runs <paramref name="read"/> on a new context.</summary>
    /// <param name="read">The work to do with the context.</param>
    /// <returns>What <paramref name="read"/> returned; or why the database could not be migrated or read.</returns>
    public async Task<Result<T, string>> ReadAsync<T>(
        Func<PhotoIndexDbContext, CancellationToken, Task<T>> read,
        CancellationToken cancellationToken,
        [CallerMemberName] string callerMemberName = "",
        [CallerFilePath] string sourceFilePath = "")
    {
        if (!migrated && await MigrateAsync(cancellationToken) is Fail<Unit, string> notMigrated) return notMigrated.Error;

        return await Try.RunAsync(async token =>
        {
            await using var context = CreateContext(OperationName(callerMemberName, sourceFilePath));

            return await read(context, token);
        }, cancellationToken).ToResultAsync(exception => exception.Message);
    }

    // Only one process migrates at a time. The system lets go of the file when a process dies, however it dies.
    private async Task<FileStream> HoldMigrationFileAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            try
            {
                return new FileStream(Path + ".migrating", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            }
            catch (IOException exception) when (exception.GetType() == typeof(IOException) && File.Exists(Path + ".migrating"))
            {
                await Task.Delay(MigrationRetryDelay, cancellationToken);
            }
        }
    }

    // EF commits a row as its own lock and waits for ever for one a killed process left. While this process holds the file, no other is migrating, so any such row is left over.
    private static async Task ReleaseAbandonedLockAsync(PhotoIndexDbContext context, CancellationToken cancellationToken)
    {
        if (await context.Database.SqlQuery<int>($"SELECT count(*) AS Value FROM sqlite_master WHERE name = '__EFMigrationsLock'").SingleAsync(cancellationToken) > 0)
            _ = await context.Database.ExecuteSqlAsync($"DELETE FROM __EFMigrationsLock", cancellationToken);
    }

    private static string OperationName(string callerMemberName, string sourceFilePath)
        => $"{System.IO.Path.GetFileNameWithoutExtension(sourceFilePath)}.{callerMemberName}";
}

/// <summary>Lets <c>dotnet ef</c> build the model without starting the app.</summary>
internal sealed class PhotoIndexDesignTimeDbContextFactory : IDesignTimeDbContextFactory<PhotoIndexDbContext>
{
    /// <inheritdoc/>
    public PhotoIndexDbContext CreateDbContext(string[] args) => new PhotoDatabase("design-time.db").CreateContext();
}
