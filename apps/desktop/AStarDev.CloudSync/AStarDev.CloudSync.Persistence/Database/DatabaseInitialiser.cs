using System.Data.Common;
using System.Runtime.CompilerServices;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.Persistence;

/// <summary>
/// Startup stage 2 work for the database: integrity check when <see cref="IntegrityCheckRecord"/> says one is due, then migrations, then write-ahead logging, or recovery mode when the file is corrupt.
/// Write-ahead logging is switched on after the migrations because the journal mode cannot change inside a transaction,
/// and without it a reader blocks the commit of a writer, which can silently lose a single-statement insert.
/// </summary>
/// <remarks>The full check reads the whole file many times over, which takes minutes on a database of a few gigabytes when memory is short, so it does not run on every start.</remarks>
internal sealed class DatabaseInitialiser(
    IOptions<DatabaseOptions> options,
    IDbContextFactory<CloudSyncDbContext> contextFactory,
    DatabaseState state,
    IntegrityCheckRecord checkRecord,
    ILogger<DatabaseInitialiser> logger) : IDatabaseInitialiser
{
    private const int SqliteCorrupt = 11;
    private const int SqliteNotADatabase = 26;

    /// <inheritdoc/>
    public async Task<Result<Unit, DatabaseError>> InitialiseAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        return await FolderOf(options.Value.Path)
            .Bind(folder => Try.Run(() => Directory.CreateDirectory(folder)).ToResult(Unavailable))
            .BindAsync(_ => CheckAsync(cancellationToken))
            .ConfigureAwait(false);
    }

    private static Result<string, DatabaseError> FolderOf(string path)
        => Option.FromNullable(Path.GetDirectoryName(Path.GetFullPath(path))).Match(
            Result<string, DatabaseError> (folder) => new Ok<string, DatabaseError>(folder),
            () => new Fail<string, DatabaseError>(new DatabaseUnavailable($"'{path}' has no folder to hold the database.")));

    private async Task<Result<Unit, DatabaseError>> CheckAsync(CancellationToken cancellationToken)
    {
        var integrity = await Try.RunAsync(CheckIntegrityWhenDueAsync, cancellationToken).ConfigureAwait(false);

        return await integrity.Match(
            findings => findings.Match(problem => Task.FromResult(EnterRecovery(problem)), () => MigrateAsync(cancellationToken)),
            exception => Task.FromResult(Unreadable(exception))).ConfigureAwait(false);
    }

    private Result<Unit, DatabaseError> Unreadable(Exception exception)
        => IsCorruption(exception) ? EnterRecovery(exception.Message) : new Fail<Unit, DatabaseError>(Unavailable(exception));

    private static DatabaseError Unavailable(Exception exception) => new DatabaseUnavailable(exception.Message);

    private static DatabaseError NotMigrated(Exception exception) => new MigrationFailed(exception.Message);

    private static bool IsCorruption(Exception exception)
        => exception is SqliteException { SqliteErrorCode: SqliteCorrupt or SqliteNotADatabase };

    private async Task<Option<string>> CheckIntegrityWhenDueAsync(CancellationToken cancellationToken)
    {
        var lastPass = await checkRecord.FindValidPassAsync(cancellationToken).ConfigureAwait(false);

        return await lastPass.Match(
            passed =>
            {
                PersistenceLog.IntegrityCheckSkipped(logger, Path.GetFileName(options.Value.Path), passed);

                return Task.FromResult(Option.None<string>());
            },
            () => CheckAndRecordAsync(cancellationToken)).ConfigureAwait(false);
    }

    private async Task<Option<string>> CheckAndRecordAsync(CancellationToken cancellationToken)
    {
        PersistenceLog.IntegrityCheckStarted(logger, Path.GetFileName(options.Value.Path));
        // Forgotten first, so a check that finds a problem or is interrupted runs again at the next start.
        checkRecord.Forget();
        var problem = await CheckIntegrityAsync(cancellationToken).ConfigureAwait(false);
        if (problem is Option<string>.None) await checkRecord.SavePassAsync(cancellationToken).ConfigureAwait(false);

        return problem;
    }

    private async Task<Option<string>> CheckIntegrityAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        var connection = context.Database.GetDbConnection();
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA integrity_check";
        await using var reader = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
        var findings = await RowsOf(reader, cancellationToken).ToListAsync(cancellationToken).ConfigureAwait(false);

        return findings is ["ok"] ? Option.None<string>() : Option.Some(string.Join("; ", findings));
    }

    private static async IAsyncEnumerable<string> RowsOf(DbDataReader reader, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (await reader.ReadAsync(cancellationToken).ConfigureAwait(false))
            yield return reader.GetString(0);
    }

    private async Task<Result<Unit, DatabaseError>> MigrateAsync(CancellationToken cancellationToken)
    {
        var migration = await Try.RunAsync(ApplyMigrationsAsync, cancellationToken).ConfigureAwait(false);

        return migration.Match(
            _ => Ready(),
            exception => IsCorruption(exception) ? EnterRecovery(exception.Message) : new Fail<Unit, DatabaseError>(NotMigrated(exception)));
    }

    private Result<Unit, DatabaseError> Ready()
    {
        state.MarkNormal();
        PersistenceLog.DatabaseReady(logger, Path.GetFileName(options.Value.Path));

        return new Ok<Unit, DatabaseError>(Unit.Instance);
    }

    private async Task<Unit> ApplyMigrationsAsync(CancellationToken cancellationToken)
    {
        await using var context = await contextFactory.CreateDbContextAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.MigrateAsync(cancellationToken).ConfigureAwait(false);
        await context.Database.ExecuteSqlRawAsync("PRAGMA journal_mode = WAL", cancellationToken).ConfigureAwait(false);

        return Unit.Instance;
    }

    private Result<Unit, DatabaseError> EnterRecovery(string reason)
    {
        state.EnterRecovery(reason);
        checkRecord.Forget();
        PersistenceLog.DatabaseCorrupt(logger, Path.GetFileName(options.Value.Path), reason, PersistenceErrorCodes.DatabaseUnavailable);

        return new Ok<Unit, DatabaseError>(Unit.Instance);
    }
}
