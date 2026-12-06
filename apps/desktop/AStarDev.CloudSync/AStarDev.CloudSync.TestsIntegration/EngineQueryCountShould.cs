using AStarDev.CloudSync.Domain;
using AStarDev.CloudSync.FakeProvider;
using AStarDev.CloudSync.Persistence;
using AStarDev.CloudSync.Ports;
using AStarDev.CloudSync.SyncEngine;
using AStarDev.FunctionalParadigm;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace AStarDev.CloudSync.TestsIntegration;

[Collection("Operation scheduler metrics")]
public sealed class EngineQueryCountShould
{
    private static readonly DateTimeOffset Stamp = new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
    private static readonly RemoteItemId Docs = new("root");

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task plan_without_loading_whole_operations_or_counting_every_job()
    {
        var sql = new SqlRecorder();
        await using var host = CreateHost(sql, new FakeCloudProvider(pageSize: 100));
        var job = await SeedAsync(host);
        await AddRemoteAsync(host, job, 3);
        (await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token)).ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value.Queued.ShouldBe(3);
        sql.Reset();

        var again = await host.Services.GetRequiredService<SyncPlanner>().PlanAsync(job, Token);

        again.ShouldBeOfType<Ok<PlanSummary, StoreError>>().Value.Queued.ShouldBe(0);
        var operationReads = sql.Commands.Where(command => command.Contains("\"Operations\"", StringComparison.Ordinal)).ToList();
        operationReads.ShouldNotBeEmpty();
        operationReads.ShouldAllBe(command => !command.Contains("GROUP BY", StringComparison.Ordinal) && !command.Contains("\"LastError\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task forget_many_items_with_as_many_queries_as_one()
    {
        var sql = new SqlRecorder();
        await using var host = CreateHost(sql, new FakeCloudProvider(pageSize: 100));
        var job = await SeedAsync(host);

        var one = await ForgetAsync(host, sql, job, "one", 1);
        var many = await ForgetAsync(host, sql, job, "many", 20);

        many.ShouldBe(one);
        (await ItemsAsync(host, job)).ShouldBeEmpty();
        (await KnownAsync(host, job)).ShouldBeEmpty();
    }

    [Fact]
    public async Task look_up_the_account_once_for_all_the_delta_pages_of_a_scope()
    {
        var provider = new FakeCloudProvider(pageSize: 2);
        await using var host = CreateHost(new SqlRecorder(), provider);
        var job = await SeedAsync(host);
        (await host.Services.GetRequiredService<InitialCrawler>().CrawlAsync(job, Token)).ShouldBeOfType<Ok<CrawlSummary, StoreError>>();
        provider.ScriptChanges(Docs, [.. Enumerable.Range(0, 5).Select(index => new ProviderChange(ChangeKind.Created, new RemoteItemId($"n{index}"), new ProviderItem(new RemoteItemId($"n{index}"), new RelativePath($"n{index}.txt"), ItemType.File, 1, Stamp)))]);
        var accounts = new CountingJobAccounts(host.Services.GetRequiredService<IJobAccounts>());
        var deltas = new DeltaProcessingService(
            new CrawlContext(provider, accounts, host.Services.GetRequiredService<IItemIndexStore>(), host.Services.GetRequiredService<ISyncScopeStore>(), new RecordingProgressSink()),
            host.Services.GetRequiredService<InitialCrawler>(),
            host.Services.GetRequiredService<JobDiskGate>(),
            TimeProvider.System,
            NullLogger<DeltaProcessingService>.Instance);

        var outcome = await deltas.ProcessScopeAsync(new SyncScope(job, Docs), Token);

        outcome.ShouldBeOfType<Ok<int, DeltaError>>().Value.ShouldBe(5);
        accounts.Lookups.ShouldBe(1);
    }

    private static async Task<int> ForgetAsync(DatabaseTestHost host, SqlRecorder sql, SyncJobId job, string prefix, int count)
    {
        await AddRemoteAsync(host, job, count, prefix);
        var items = await ItemsAsync(host, job);
        var known = host.Services.GetRequiredService<IKnownSnapshotStore>();
        foreach (var item in items)
        {
            var operation = new OperationId(Guid.NewGuid());
            (await known.StageAsync(job, operation, item.ItemId, new KnownSnapshot(item.Path, 1, Stamp, null, null), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
            (await known.CommitAsync(operation, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        }

        sql.Reset();
        (await host.Services.GetRequiredService<IPlanStore>().SaveAsync(new PlanBatch(job, [.. items.Select(item => item.ItemId)], [], []), Token)).ShouldBeOfType<Ok<IReadOnlyList<ConflictId>, StoreError>>();

        return sql.Commands.Count(command => command.TrimStart().StartsWith("SELECT", StringComparison.Ordinal));
    }

    private static DatabaseTestHost CreateHost(SqlRecorder sql, FakeCloudProvider provider)
        => DatabaseTestHost.Create(services =>
        {
            services.AddSingleton<ICloudProvider>(provider);
            services.AddSingleton<ICrawlProgressSink>(new RecordingProgressSink());
            services.AddSingleton<TimeProvider>(new InstantTimeProvider());
            services.AddSyncEngine();
            services.ConfigureDbContext<CloudSyncDbContext>(options => options.AddInterceptors(sql));
        });

    private static async Task<SyncJobId> SeedAsync(DatabaseTestHost host)
    {
        await host.Services.GetRequiredService<IDatabaseInitialiser>().InitialiseAsync(Token);
        var account = new Account(new AccountId(Guid.NewGuid()), "OneDrive", "ada@example.com", "acct-1", Stamp);
        var job = new SyncJob(new SyncJobId(Guid.NewGuid()), account.Id, "OneDrive", Path.GetTempPath(), new RemoteItemId("root"), BootstrapMode.Merge, true, Stamp, Stamp);
        (await host.Services.GetRequiredService<IAccountStore>().AddAsync(account, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncJobStore>().AddAsync(job, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
        (await host.Services.GetRequiredService<ISyncScopeStore>().AddAsync(new SyncScope(job.Id, Docs), Token)).ShouldBeOfType<Ok<Unit, StoreError>>();

        return job.Id;
    }

    private static async Task AddRemoteAsync(DatabaseTestHost host, SyncJobId job, int count, string prefix = "file")
    {
        IReadOnlyList<ProviderItem> items = [.. Enumerable.Range(0, count).Select(index => new ProviderItem(new RemoteItemId($"{prefix}{index}"), new RelativePath($"{prefix}{index}.txt"), ItemType.File, 1, Stamp))];
        (await host.Services.GetRequiredService<IItemIndexStore>().SavePageAsync(new SyncScope(job, Docs), items, CrawlCheckpoint.None, Stamp, Token)).ShouldBeOfType<Ok<Unit, StoreError>>();
    }

    private static async Task<IReadOnlyList<StoredItem>> ItemsAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IItemStateStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<StoredItem>, StoreError>>().Value;

    private static async Task<IReadOnlyList<KnownEntry>> KnownAsync(DatabaseTestHost host, SyncJobId job)
        => (await host.Services.GetRequiredService<IKnownSnapshotStore>().ListAsync(job, Token)).ShouldBeOfType<Ok<IReadOnlyList<KnownEntry>, StoreError>>().Value;

    private sealed class CountingJobAccounts(IJobAccounts inner) : IJobAccounts
    {
        public int Lookups { get; private set; }

        public Task<Result<string, StoreError>> AccountIdentifierAsync(SyncJobId jobId, CancellationToken cancellationToken)
        {
            Lookups++;

            return inner.AccountIdentifierAsync(jobId, cancellationToken);
        }
    }
}
