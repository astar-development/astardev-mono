using AStarDev.CloudSync.Persistence;
using AStarDev.FunctionalParadigm;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace AStarDev.CloudSync.TestsIntegration;

public sealed class IntegrityCheckShould
{
    private const int CheckSkipped = 4009;
    private const int CheckStarted = 4010;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task enter_recovery_mode_on_a_corrupt_database()
    {
        await using var host = DatabaseTestHost.Create();
        var corrupt = new string('x', 8192);
        Directory.CreateDirectory(Path.GetDirectoryName(host.DatabasePath)!);
        await File.WriteAllTextAsync(host.DatabasePath, corrupt, Token);

        var result = await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var state = host.Services.GetRequiredService<IDatabaseState>();

        result.ShouldBeOfType<Ok<Unit, DatabaseError>>();
        state.Mode.ShouldBe(DatabaseMode.Recovery);
        state.RecoveryReason.ShouldNotBeNullOrWhiteSpace();
        (await File.ReadAllTextAsync(host.DatabasePath, Token)).ShouldBe(corrupt);
    }

    [Fact]
    public async Task stay_in_normal_mode_on_a_healthy_database()
    {
        await using var host = DatabaseTestHost.Create();

        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var state = host.Services.GetRequiredService<IDatabaseState>();

        state.Mode.ShouldBe(DatabaseMode.Normal);
        state.RecoveryReason.ShouldBeNull();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    public async Task skip_the_check_after_a_clean_stop_when_one_passed_in_the_last_seven_days(int days)
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        start.Now += TimeSpan.FromDays(days);

        await InitialiseAsync(host);

        start.EventIds.ShouldContain(CheckSkipped);
        start.EventIds.ShouldNotContain(CheckStarted);
        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Normal);
    }

    [Theory]
    [InlineData(7.01)]
    [InlineData(-1)]
    public async Task run_the_check_when_the_last_pass_is_too_old_or_in_the_future(double days)
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        start.Now += TimeSpan.FromDays(days);

        await InitialiseAsync(host);

        start.EventIds.ShouldContain(CheckStarted);
    }

    [Fact]
    public async Task count_the_seven_days_from_the_last_check_and_not_from_a_start_that_skipped_it()
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        start.Now += TimeSpan.FromDays(5);
        await InitialiseAsync(host);
        await host.RestartAsync();
        start.EventIds.Clear();
        start.Now += TimeSpan.FromDays(5);

        await InitialiseAsync(host);

        start.EventIds.ShouldContain(CheckStarted);
    }

    [Fact]
    public async Task run_the_check_when_the_last_stop_left_the_write_ahead_log_behind()
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        await File.WriteAllBytesAsync(host.DatabasePath + "-wal", [], Token);

        await InitialiseAsync(host);

        start.EventIds.ShouldContain(CheckStarted);
    }

    [Fact]
    public async Task run_the_check_when_the_record_of_the_last_pass_is_unreadable()
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        await File.WriteAllTextAsync(RecordPath(host), "not a date", Token);

        await InitialiseAsync(host);

        start.EventIds.ShouldContain(CheckStarted);
    }

    [Fact]
    public async Task check_again_on_every_start_until_a_corrupt_database_is_replaced()
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        await BreakAnIndexAsync(host.DatabasePath);
        File.Exists(host.DatabasePath + "-wal").ShouldBeFalse();
        start.Now += TimeSpan.FromDays(8);
        await InitialiseAsync(host);
        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Recovery);
        await host.RestartAsync();

        await InitialiseAsync(host);

        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Recovery);
    }

    [Fact]
    public async Task enter_recovery_mode_when_a_skipped_check_meets_an_unreadable_file()
    {
        var start = new StartLog();
        await using var host = await StartedAndStoppedAsync(start);
        await File.WriteAllTextAsync(host.DatabasePath, new string('x', 8192), Token);

        var result = await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);

        result.ShouldBeOfType<Ok<Unit, DatabaseError>>();
        start.EventIds.ShouldContain(CheckSkipped);
        host.Services.GetRequiredService<IDatabaseState>().Mode.ShouldBe(DatabaseMode.Recovery);
        File.Exists(RecordPath(host)).ShouldBeFalse();
    }

    private static string RecordPath(DatabaseTestHost host) => host.DatabasePath + ".checked";

    private static async Task<DatabaseTestHost> StartedAndStoppedAsync(StartLog start)
    {
        var host = DatabaseTestHost.Create(services => services.AddSingleton<TimeProvider>(start).AddSingleton<ILoggerProvider>(new StartLogProvider(start)));
        await InitialiseAsync(host);
        await host.RestartAsync();
        start.EventIds.Clear();

        return host;
    }

    private static async Task InitialiseAsync(DatabaseTestHost host)
        => (await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token)).ShouldBeOfType<Ok<Unit, DatabaseError>>();

    private static async Task BreakAnIndexAsync(string databasePath)
    {
        await using var connection = new SqliteConnection($"Data Source={databasePath};Pooling=False");
        await connection.OpenAsync(Token);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE Broken (A INTEGER, B INTEGER);
            CREATE INDEX IX_Broken ON Broken (A);
            INSERT INTO Broken VALUES (1, 2);
            PRAGMA writable_schema = ON;
            UPDATE sqlite_master SET sql = 'CREATE INDEX IX_Broken ON Broken (B)' WHERE name = 'IX_Broken';
            """;
        await command.ExecuteNonQueryAsync(Token);
    }

    private sealed class StartLog : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);

        public List<int> EventIds { get; } = [];

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class StartLogProvider(StartLog start) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => categoryName.EndsWith("DatabaseInitialiser", StringComparison.Ordinal) ? this : Microsoft.Extensions.Logging.Abstractions.NullLogger.Instance;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => start.EventIds.Add(eventId.Id);

        public void Dispose()
        {
        }
    }
}
