using System.Collections.Concurrent;
using AStarDev.FunctionalParadigm;
using AStarDev.PhotoAndFileManager.PhotoIndex;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.Logging;

namespace AStarDev.PhotoAndFileManager.TestsUnit.PhotoIndex;

public sealed class PhotoDatabaseShould : IDisposable
{
    private readonly TemporaryPhotoDatabase temporary = new();

    [Fact]
    public void live_under_xdg_data_home()
        => PhotoDatabase.DefaultPath("/data", "/home/ada").ShouldBe("/data/astardev-photomanager/photos.db");

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void live_under_the_home_local_share_folder_when_xdg_data_home_is_unset(string? xdgDataHome)
        => PhotoDatabase.DefaultPath(xdgDataHome, "/home/ada").ShouldBe("/home/ada/.local/share/astardev-photomanager/photos.db");

    [Fact]
    public async Task create_its_folder_and_tables_in_write_ahead_log_mode()
    {
        var database = await temporary.MigratedAsync();

        await using var context = database.CreateContext();
        var mode = await context.Database.SqlQueryRaw<string>("SELECT journal_mode AS Value FROM pragma_journal_mode").SingleAsync(TestContext.Current.CancellationToken);
        var tables = await context.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type = 'table'").ToListAsync(TestContext.Current.CancellationToken);
        mode.ShouldBe("wal");
        tables.ShouldContain("Photos");
        tables.ShouldContain("Settings");
        tables.ShouldContain("SyncState");
        (await context.Database.GetPendingMigrationsAsync(TestContext.Current.CancellationToken)).ShouldBeEmpty();
    }

    [Fact]
    public async Task migrate_once_when_the_hosted_services_start_together()
    {
        var token = TestContext.Current.CancellationToken;

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => temporary.Database.MigrateAsync(token)));

        results.ShouldAllBe(result => result is Ok<Unit, string>);
    }

    [Fact]
    public async Task allow_other_photo_manager_writers_time_to_finish()
    {
        var database = await temporary.MigratedAsync();

        await using var context = database.CreateContext();
        var connection = (SqliteConnection)context.Database.GetDbConnection();
        var builder = new SqliteConnectionStringBuilder(connection.ConnectionString);

        builder.DefaultTimeout.ShouldBe(60);
    }

    [Fact]
    public async Task let_other_writers_commit_while_a_deferred_transaction_only_reads()
    {
        var token = TestContext.Current.CancellationToken;
        var database = await temporary.MigratedAsync();
        await using var reader = database.CreateContext();
        await using var sqliteTransaction = await database.BeginDeferredTransactionAsync(reader, token);
        await using var transaction = await reader.Database.UseTransactionAsync(sqliteTransaction, token)
            ?? throw new InvalidOperationException("The deferred photo index transaction could not be attached to its context.");
        _ = await reader.Photos.CountAsync(token);

        await SaveSettingAsync().WaitAsync(TimeSpan.FromSeconds(5), token);

        async Task SaveSettingAsync()
        {
            await using var writer = database.CreateContext();
            writer.Settings.Add(new PhotoIndexSetting { Key = Guid.NewGuid().ToString(), Value = "value" });
            _ = await writer.SaveChangesAsync(token);
        }
    }

    [Fact]
    public async Task tag_transactions_with_the_calling_operation_and_log_their_duration()
    {
        var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(logs));
        var database = new PhotoDatabase(temporary.Database.Path, loggerFactory);
        _ = await database.MigrateAsync(TestContext.Current.CancellationToken);
        await using (var context = database.CreateContext())
        {
            await using var transaction = await context.Database.BeginTransactionAsync(TestContext.Current.CancellationToken);
            context.Settings.Add(new PhotoIndexSetting { Key = Guid.NewGuid().ToString(), Value = "value" });
            _ = await context.SaveChangesAsync(TestContext.Current.CancellationToken);
            await transaction.CommitAsync(TestContext.Current.CancellationToken);
        }

        logs.Messages.ShouldContain(message => message.Contains("PhotoDatabaseShould.tag_transactions_with_the_calling_operation_and_log_their_duration", StringComparison.Ordinal)
            && message.Contains("transaction started", StringComparison.OrdinalIgnoreCase));
        logs.Messages.ShouldContain(message => message.Contains("PhotoDatabaseShould.tag_transactions_with_the_calling_operation_and_log_their_duration", StringComparison.Ordinal)
            && message.Contains("transaction completed", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task track_writer_lock_duration_for_deferred_transactions()
    {
        var logs = new CapturingLoggerProvider();
        using var loggerFactory = LoggerFactory.Create(builder => builder.SetMinimumLevel(LogLevel.Debug).AddProvider(logs));
        var database = new PhotoDatabase(temporary.Database.Path, loggerFactory);
        var token = TestContext.Current.CancellationToken;
        _ = await database.MigrateAsync(token);
        await using (var context = database.CreateContext())
        {
            await using var sqliteTransaction = await database.BeginDeferredTransactionAsync(context, token);
            await using var transaction = await context.Database.UseTransactionAsync(sqliteTransaction, token)
                ?? throw new InvalidOperationException("The deferred photo index transaction could not be attached to its context.");
            context.Settings.Add(new PhotoIndexSetting { Key = Guid.NewGuid().ToString(), Value = "value" });
            _ = await context.SaveChangesAsync(token);
            await transaction.CommitAsync(token);
        }

        logs.Messages.ShouldContain(message => message.Contains("PhotoDatabaseShould.track_writer_lock_duration_for_deferred_transactions", StringComparison.Ordinal)
            && message.Contains("mode deferred", StringComparison.OrdinalIgnoreCase));
        logs.Messages.ShouldContain(message => message.Contains("PhotoDatabaseShould.track_writer_lock_duration_for_deferred_transactions", StringComparison.Ordinal)
            && message.Contains("writer lock", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task list_every_file_again_after_adding_categories_and_places_so_photos_already_indexed_get_theirs()
    {
        var token = TestContext.Current.CancellationToken;
        _ = Directory.CreateDirectory(Path.GetDirectoryName(temporary.Database.Path)!);
        await using (var context = temporary.Database.CreateContext())
        {
            await context.GetService<IMigrator>().MigrateAsync("20261212060652_AddPhotoMarks", cancellationToken: token);
            _ = await context.Database.ExecuteSqlRawAsync("INSERT INTO SyncState (Id, ChangeCursor, RunChangeCursor, RunSinceChange, RunAfterItemId, RunNumber) VALUES (1, 40, 41, 40, 'A', 3)", token);
        }

        var database = await temporary.MigratedAsync();

        await using var migrated = database.CreateContext();
        var state = await migrated.SyncState.SingleAsync(token);
        (state.ChangeCursor, state.RunChangeCursor, state.RunSinceChange, state.RunAfterItemId, state.RunNumber).ShouldBe(((long?)null, (long?)null, (long?)null, (Guid?)null, 3L));
    }

    public void Dispose() => temporary.Dispose();

    private sealed class CapturingLoggerProvider : ILoggerProvider
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => new CapturingLogger(Messages);

        public void Dispose()
        {
        }

        private sealed class CapturingLogger(ConcurrentQueue<string> messages) : ILogger
        {
            public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

            public bool IsEnabled(LogLevel logLevel) => true;

            public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
                => messages.Enqueue(formatter(state, exception));
        }
    }
}
