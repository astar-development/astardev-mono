using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace AStarDev.CloudSync.SyncEngine.TestsUnit;

public sealed class OperationSchedulerShould
{
    [Fact]
    public async Task log_through_the_generated_messages()
    {
        var logger = new RecordingLogger<OperationScheduler>();
        await using var scheduler = new OperationScheduler(new FailingOperationStore(), new DefaultSettingsStore(), new NoOperationExecutor(), Options.Create(new OperationSchedulerOptions { PollInterval = TimeSpan.FromMinutes(1) }), TimeProvider.System, logger);

        scheduler.Start();
        await WaitForAsync(logger, TestContext.Current.CancellationToken);

        logger.Entries.ShouldContain(entry => entry.EventId == 1203 && entry.Level == LogLevel.Error);
    }

    [Fact]
    public async Task include_the_error_code_when_logging_a_failure()
    {
        var logger = new RecordingLogger<OperationScheduler>();
        await using var scheduler = new OperationScheduler(new FailingOperationStore(), new DefaultSettingsStore(), new NoOperationExecutor(), Options.Create(new OperationSchedulerOptions { PollInterval = TimeSpan.FromMinutes(1) }), TimeProvider.System, logger);

        scheduler.Start();
        await WaitForAsync(logger, TestContext.Current.CancellationToken);

        logger.Entries.ShouldContain(entry => entry.EventId == 1203 && entry.Message.Contains("CS-PORTS-0008", StringComparison.Ordinal));
    }

    [Fact]
    public async Task dead_letter_a_graph_409_as_a_failed_operation_and_never_record_a_conflict()
    {
        var token = TestContext.Current.CancellationToken;
        var stamp = new DateTimeOffset(2026, 11, 22, 0, 0, 0, TimeSpan.Zero);
        var directory = Path.Combine(Path.GetTempPath(), $"cloudsync-scheduler-{Guid.NewGuid():N}");
        var builder = Host.CreateApplicationBuilder();
        builder.Configuration[$"{DatabaseOptions.ConfigurationSection}:{nameof(DatabaseOptions.Path)}"] = Path.Combine(directory, "cloudsync.db");
        builder.Configuration[$"{TelemetryDatabaseOptions.ConfigurationSection}:{nameof(TelemetryDatabaseOptions.Path)}"] = Path.Combine(directory, "telemetry.db");
        builder.Logging.ClearProviders();
        builder.Services.AddCloudSyncPersistence();
        builder.Services.AddSingleton<TimeProvider>(TimeProvider.System);
        builder.Services.AddSingleton<IOperationExecutor>(new GraphConflictExecutor());
        builder.Services.AddSyncEngine();
        builder.Services.Configure<OperationSchedulerOptions>(options => options.MaxAttempts = 1);
        using var host = builder.Build();
        try
        {
            var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", stamp);
            var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", "/home/ada/OneDrive", new RemoteItemId("root"), BootstrapMode.Merge, true, stamp, stamp);
            var operation = new Operation(new OperationId(Guid.NewGuid()), job.Id, new ItemId(Guid.NewGuid()), OperationType.UploadFile, OperationPriority.Background, OperationStatus.Pending, 0, stamp, null, stamp);
            var store = host.Services.GetRequiredService<IOperationStore>();
            await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(token);
            (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, token)).ShouldBeOfType<Ok<Unit, StoreError>>();
            (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, token)).ShouldBeOfType<Ok<Unit, StoreError>>();
            (await store.EnqueueAsync(operation, token)).ShouldBeOfType<Ok<Unit, StoreError>>();

            (await host.Services.GetRequiredService<OperationScheduler>().RunOnceAsync(token)).ShouldBeOfType<Ok<bool, StoreError>>().Value.ShouldBeTrue();

            var deadLetter = (await store.ListDeadLettersAsync(0, 10, token)).ShouldBeOfType<Ok<Page<Operation>, StoreError>>().Value.Items.ShouldHaveSingleItem();
            deadLetter.LastError.ShouldNotBeNull().ShouldContain("Graph returned 409 Conflict");
            (await host.Services.GetRequiredService<IConflictStore>().CountOpenAsync(token)).ShouldBeOfType<Ok<int, StoreError>>().Value.ShouldBe(0);
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            if (Directory.Exists(directory)) Directory.Delete(directory, recursive: true);
        }
    }

    private static async Task WaitForAsync(RecordingLogger<OperationScheduler> logger, CancellationToken cancellationToken)
    {
        while (logger.Entries.Count == 0) await Task.Delay(10, cancellationToken);
    }

    // What the OneDrive provider returns for a Graph 409 (GraphErrors maps it to Transient).
    private sealed class GraphConflictExecutor : IOperationExecutor
    {
        public Task<Result<Unit, ProviderError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken)
            => Task.FromResult<Result<Unit, ProviderError>>(new Fail<Unit, ProviderError>(new Transient("Graph returned 409 Conflict")));
    }

    private sealed class NoOperationExecutor : IOperationExecutor
    {
        public Task<Result<Unit, ProviderError>> ExecuteAsync(Operation operation, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

}
