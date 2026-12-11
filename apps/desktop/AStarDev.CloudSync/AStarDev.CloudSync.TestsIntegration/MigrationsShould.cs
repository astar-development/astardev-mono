using AStarDev.CloudSync.Persistence;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class MigrationsShould
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task create_the_schema_on_an_empty_database()
    {
        await using var host = DatabaseTestHost.Create();

        var result = await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var tables = await TableNamesAsync(host.DatabasePath);

        result.ShouldBeOfType<Ok<Unit, DatabaseError>>();
        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Normal);
        tables.ShouldBe([
            "Accounts",
            "Categories",
            "ChangeCounter",
            "ClassificationState",
            "Conflicts",
            "CrawlCheckpoints",
            "DeltaStates",
            "EventJournal",
            "FileLinks",
            "FileSearch",
            "ItemSnapshots",
            "Items",
            "KnownSnapshots",
            "Operations",
            "PendingFolderMoves",
            "ProviderState",
            "RemovedFolders",
            "RemovedItems",
            "Settings",
            "StagedKnownSnapshots",
            "SyncJobs",
            "SyncScopes",
            "Terms"]);
    }

    [Fact]
    public async Task keep_the_file_search_triggers_and_add_the_change_number_triggers()
    {
        await using var host = DatabaseTestHost.Create();

        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);

        (await NamesAsync(host.DatabasePath, "trigger")).ShouldBe([
            "Changes_ItemAdded", "Changes_ItemChanged", "Changes_ItemRemoved", "Changes_LinkAdded", "Changes_LinkRemoved", "Changes_SnapshotAdded", "Changes_SnapshotChanged", "Changes_SnapshotRemoved", "Changes_TermChanged",
            "FileSearch_CategoryRenamed", "FileSearch_ItemAdded", "FileSearch_ItemChanged", "FileSearch_LinkAdded", "FileSearch_LinkRemoved", "FileSearch_SnapshotAdded", "FileSearch_SnapshotChanged", "FileSearch_SnapshotRemoved", "FileSearch_TermChanged"]);
    }

    [Fact]
    public async Task leave_the_schema_and_data_alone_when_applied_twice()
    {
        await using var host = DatabaseTestHost.Create();
        var initialiser = host.Services.GetRequiredService<IDatabaseInitialiser>();
        await initialiser.InitialiseAsync(Token);

        var second = await initialiser.InitialiseAsync(Token);

        second.ShouldBeOfType<Ok<Unit, DatabaseError>>();
        (await TableNamesAsync(host.DatabasePath)).Count.ShouldBe(23);
    }

    [Fact]
    public async Task apply_the_settings_migration_to_an_existing_database()
    {
        await using var host = DatabaseTestHost.Create();
        var initialiser = host.Services.GetRequiredService<IDatabaseInitialiser>();
        await initialiser.InitialiseAsync(Token);
        await ExecuteAsync(host.DatabasePath, "DROP TABLE Settings; DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%AddSettings';");
        (await TableNamesAsync(host.DatabasePath)).ShouldNotContain("Settings");

        var result = await initialiser.InitialiseAsync(Token);

        result.ShouldBeOfType<Ok<Unit, DatabaseError>>();
        (await TableNamesAsync(host.DatabasePath)).ShouldContain("Settings");
    }

    [Fact]
    public async Task keep_only_the_latest_snapshot_per_item_and_source_when_applied_to_an_existing_database()
    {
        await using var host = DatabaseTestHost.Create();
        var initialiser = host.Services.GetRequiredService<IDatabaseInitialiser>();
        await initialiser.InitialiseAsync(Token);
        await ExecuteAsync(host.DatabasePath, $"DROP INDEX IX_ItemSnapshots_ItemId_SnapshotSource; CREATE INDEX IX_ItemSnapshots_ItemId ON ItemSnapshots (ItemId); DELETE FROM __EFMigrationsHistory WHERE MigrationId LIKE '%KeepLatestItemSnapshot'; {SnapshotInsert}");

        var result = await initialiser.InitialiseAsync(Token);

        result.ShouldBeOfType<Ok<Unit, DatabaseError>>();
        (await QueryAsync(host.DatabasePath, "SELECT ItemId || '|' || SnapshotSource || '|' || Size FROM ItemSnapshots ORDER BY ItemId, SnapshotSource")).ShouldBe(["A|Local|3", "A|Remote|2", "B|Local|5"]);
    }

    [Fact]
    public async Task honour_cancellation()
    {
        await using var host = DatabaseTestHost.Create();
        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();

        await Should.ThrowAsync<OperationCanceledException>(() => host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(cancelled.Token));
    }

    private const string SnapshotInsert = "PRAGMA foreign_keys = OFF; INSERT INTO ItemSnapshots (Id, ItemId, Size, ModifiedUtc, ObservedUtc, SnapshotSource) VALUES "
        + "('1', 'A', 1, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', 'Local'), "
        + "('2', 'A', 3, '2026-01-01 00:00:00+00:00', '2026-01-03 00:00:00+00:00', 'Local'), "
        + "('3', 'A', 2, '2026-01-01 00:00:00+00:00', '2026-01-02 00:00:00+00:00', 'Local'), "
        + "('4', 'A', 1, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', 'Remote'), "
        + "('5', 'A', 2, '2026-01-01 00:00:00+00:00', '2026-01-02 00:00:00+00:00', 'Remote'), "
        + "('6', 'B', 5, '2026-01-01 00:00:00+00:00', '2026-01-01 00:00:00+00:00', 'Local');";

    private static async Task<List<string>> QueryAsync(string databasePath, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        var rows = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token)) rows.Add(reader.GetString(0));

        return rows;
    }

    private static async Task ExecuteAsync(string databasePath, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(Token);
    }

    private static Task<List<string>> TableNamesAsync(string databasePath) => NamesAsync(databasePath, "table");

    private static async Task<List<string>> NamesAsync(string databasePath, string type)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.Parameters.AddWithValue("$type", type);
        command.CommandText = "SELECT name FROM sqlite_master WHERE type = $type AND name NOT LIKE '\\_\\_%' ESCAPE '\\' AND name NOT LIKE 'sqlite\\_%' ESCAPE '\\' ORDER BY name";
        var names = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(Token);
        while (await reader.ReadAsync(Token)) names.Add(reader.GetString(0));

        return names;
    }
}
